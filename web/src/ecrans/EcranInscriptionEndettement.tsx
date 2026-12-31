// L'INSCRIPTION D'ENDETTEMENT (PROC_CINS ; plan-502d009e, lot 2, 30/12/2026) : le type d'abord, par son nom ; il ne montre que ses etapes (ReglesInscription.cs, par etapesSelon). Le debiteur se
// cherche au registre, le creancier au repertoire du greffe, et leurs donnees se remplissent. A droite, tout le temps : ce qui sera inscrit, facture et edite, et ce qui manque.
// LES CHIFFRES DU RECAPITULATIF sont ceux de l'ecrivain, jamais recalcules ici : des que rien ne manque, la saisie part en « Vérifier » (rien n'est ecrit) et ses propositions
// « Récapitulatif › … » et « Facturation › Articles » se lisent a droite. L'envoi, le brouillon, le lot et les demandes en cours sont ceux de FormeSaisie.tsx, aux memes cles.
import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import { useBrouillon, useRepere } from '../brouillons'
import { blocsLarges, famillesDe, tailleDeSection } from '../composants/blocs'
import { EnCours } from '../composants/ListeModerne'
import { Mosaique } from '../composants/Mosaique'
import { ChampCommune } from '../composants/SaisieAdresse'
import { Intitule, Vignette } from '../composants/Vignette'
import type { ChampEcranVue, DescripteurEcranVue, MarcheEcranVue } from '../plan/types'
import {
  AUTRES_CREANCIERS, AUTRES_DEBITEURS, ARTICLES, BATEAU, BIEN, CIVILITE_CREANCIER, CIVILITE_DEBITEUR, CLIENT, CLIENT_EXPEDITION, CREANCE, CREANCIER, DATE_INSCRIPTION, DEBITEUR, DECISION, DEMANDE_RSM, EDITIONS, ETAT_NAVIRE, FACTURATION, GESTION,
  HORS_RCS, INSCRIPTION, LA_DECISION, MENTION, MENTION_VISIBLE, MONNAIE, MONTANT, NOM_CREANCIER, NUMERO_BATEAU, NOM_DEBITEUR, RECAPITULATIF, REPERTOIRE, SIREN_DEBITEUR, TYPE, TYPES_COURANTS, court, chercher, lireArticles,
  lireEditions, lireFiche, manques, montantLisible, sansEspace, nomDeDemande, suiteEcrite, totalFacture, typesDe, type Identite, type TypeInscription,
} from './endettement/inscription'
import { ChoixBateau } from './endettement/Bateau'
import { ChoixArticles, ChoixClient, ChoixPersonne, REGISTRE, REPERTOIRE_CREANCIERS, Recherche, Suivants, creancierDe, estDebiteur, estPhysique, horsRcsDe, identiteDe } from './endettement/Personnes'
import { ChoixDuDossier, useChoixDuDossier } from './formes/choixDuDossier'
import { etapesSelon, regleChoisie, saisiesMontrees } from './formes/etapesSelon'
import { ecrireLignes, lireLignes, type LigneEditable } from './formes/ListeEditable'
import {
  Annonce, ChampSaisie, Provenance, SAISIES, TableLignes, aCorriger, cleChamp, controlerSaisies, envoyerGeste, erreursDeChamps, figee, partiesDe, refus, sansFichiers, sectionEnErreur, sectionFaite,
  useAnnonce, useErreurs, useGeste, useLignes, useSaisiesDeDepart, versLaBase, type EditionGesteVue, type ResultatGesteVue, type Saisies,
} from './formes/commun'
import { EcranInscriptionsMasse } from './EcranInscriptionsMasse'
import { ChoixMode, ModeParLot, SaisieParLot } from './formes/SaisieParLot'
import { TableauEditionsGeste } from './formes/TableauEditionsGeste'

/** Les etapes qu'on ne remplit pas d'habitude : une bande de titres et de resumes sous les autres ; ouverte, l'etape se montre dessous, et les titres ne bougent pas. */
const REPLIEES = new Set([INSCRIPTION, 'Autres débiteurs', AUTRES_CREANCIERS, MENTION, FACTURATION, EDITIONS, "Commande d'état", DECISION])
/** Celles qui portent des lignes ou des articles : toute la largeur. Debiteur et creancier vont cote a cote : toute l'inscription se voit sans defiler (demande du 31/12/2026, conv-3309). */
const EN_LARGE = new Set([BATEAU, EDITIONS, FACTURATION, DECISION])
/** Les etapes toujours ouvertes qui vont a deux par ligne, meme avec beaucoup de champs. */
const A_DEUX = new Set([DEBITEUR, CREANCIER])
const ORDRE = [BATEAU, DEBITEUR, CREANCIER, CREANCE, BIEN, 'Parts nanties', "Acte d'endettement", 'Warrant', 'Acteur avisé', INSCRIPTION, MENTION, "Commande d'état", EDITIONS, FACTURATION, DECISION]
const TITRES: Readonly<Record<string, string>> = { [INSCRIPTION]: 'Dates', [DECISION]: 'Dossier incomplet ou irrecevable' }
const VALIDER: Readonly<Record<string, string>> = { '': 'Valider l’inscription', Réclamer: 'Enregistrer la réclamation', Refuser: 'Enregistrer le refus', 'Mettre en attente': 'Mettre la demande en attente' }
/** Les documents qui n'ont de sens qu'avec une reclamation ou un refus, et ceux d'une inscription validee. */
const DE_LA_DECISION = new Set(['Sans lettre de réclamation ou de refus', 'Sans lettre recommandée'])
/** Le temps de finir de taper avant de faire recalculer. */
const DELAI_CALCUL = 700

export function EcranInscriptionEndettement({ descripteur: d }: { descripteur: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const { vue, lignes, relire } = lues
  const [saisies, poserSaisies] = useBrouillon<Saisies>('saisie', useSaisiesDeDepart(), { ...SAISIES, jamaisGarde: sansFichiers(d.sections) })
  const choix = useChoixDuDossier(d, '', '')
  const lire = (cle: string) => saisies[cle] ?? ''
  const toutes = partiesDe(d)
  const regle = regleChoisie(d, choix, lire)
  const etapes = etapesSelon(toutes, regle, lire)
  const types = typesDe(d, choix)
  const type = types.find((t) => t.code === lire(TYPE).split(' · ')[0]!.trim())
  const [annonce, annoncer] = useAnnonce()
  const jouer = useGeste(d, vue, annoncer)
  const rouges = useErreurs()
  const [parLot, poserParLot] = useRepere('par lot', false)
  const [aLaMain, poserALaMain] = useRepere('lot à la main', false)
  const [reprise, poserReprise] = useRepere<Saisies>('ligne reprise', {})
  const [identites, poserIdentites] = useRepere<Readonly<Record<string, Identite>>>('identités', {})
  const [ouvertes, poserOuvertes] = useRepere<readonly string[]>('étapes ouvertes', [])
  const [choisitType, poserChoisitType] = useState(false)
  const [demandes, montrerDemandes] = useState(false)
  const [fini, poserFini] = useState<Fini | null>(null)
  const [occupe, poserOccupe] = useState(false)

  const decision = lire(LA_DECISION).trim()
  const remplies = (): Record<string, string> => Object.fromEntries(Object.entries(saisiesMontrees(toutes, etapes, saisies)).filter(([, v]) => v.trim() !== ''))
  const poser = (neuves: Saisies) => {
    poserSaisies((avant) => ({ ...avant, ...neuves }))
    rouges.retirer(...Object.keys(neuves), ...Object.keys(neuves).map((c) => c.split(' › ')[0]!))
  }
  const retenir = (gestion: string, i: Identite) => { if (gestion !== '') poserIdentites((avant) => ({ ...avant, [gestion]: i })) }
  const manque = type ? manques(etapes, saisies, decision !== '') : []

  // LE CALCUL DE L'ECRIVAIN : quand rien ne manque, un « Vérifier » silencieux. Sa reponse vaut pour les valeurs envoyees, et pour elles seules.
  const envoi = type && manque.length === 0 && fini === null && !parLot ? JSON.stringify(remplies()) : null
  const [calcul, poserCalcul] = useState<{ envoi: string; r: ResultatGesteVue | null } | null>(null)
  const groupe = d.groupes[0] ?? d.titre
  const enBase = versLaBase(vue, { type: 'Creer', groupe, ids: [], valeurs: {} })
  useEffect(() => {
    if (envoi === null || !enBase) return
    let actuel = true
    const minuteur = setTimeout(() => {
      envoyerGeste(d, { type: 'Creer', groupe, ids: [], valeurs: JSON.parse(envoi) as Saisies, verifier: true })
        .then((r) => { if (actuel) poserCalcul({ envoi, r }) }, () => { if (actuel) poserCalcul({ envoi, r: null }) })
    }, DELAI_CALCUL)
    return () => { actuel = false; clearTimeout(minuteur) }
  }, [envoi, enBase, d, groupe])
  const aJour = envoi !== null && calcul?.envoi === envoi
  const calcule = envoi !== null ? calcul?.r ?? null : null
  const propose = (cle: string) => calcule?.propositions?.[cle] ?? ''
  const refusees = aJour ? Object.entries(erreursDeChamps(calcule)) : []

  const ouvrirEtape = (titre: string) => poserOuvertes((avant) => (avant.includes(titre) ? avant : [...avant, titre]))
  /** Mene l'agent au champ, son etape ouverte. */
  const aller = (cle: string) => {
    ouvrirEtape(cle.split(' › ')[0]!)
    poserChoisitType(false); montrerDemandes(false)
    setTimeout(() => {
      const racine = rouges.racine.current
      const cible = [...racine?.querySelectorAll<HTMLElement>('[data-cle]') ?? []].find((e) => e.dataset.cle === cle) ?? [...racine?.querySelectorAll<HTMLElement>('[data-etape]') ?? []].find((e) => e.dataset.etape === cle.split(' › ')[0])
      cible?.scrollIntoView?.({ block: 'center' })
      cible?.querySelector<HTMLElement>('input, select, textarea, button')?.focus()
    }, 0)
  }
  const montrer = (e: Readonly<Record<string, string>>) => {
    for (const titre of Object.keys(e).map((c) => c.split(' › ')[0]!)) ouvrirEtape(titre)
    rouges.poser(e)
  }
  const vider = () => { poserSaisies({}); poserReprise({}); poserCalcul(null); poserOuvertes([]); rouges.poser({}); poserChoisitType(false) }

  const etapeDe = (titre: string) => etapes.find((e) => e.titre === titre)
  // Garde tel quel apres l'enregistrement : l'agent relit ce qu'il vient d'inscrire.
  const recap = (
    <dl className={envoi !== null && !aJour && enBase ? 'rig-insc__perime' : undefined}>
      <Ligne nom="Type">{type?.nom}</Ligne>
      <Ligne nom="Débiteur">{lire(HORS_RCS) === 'oui' ? [lire(cleChamp(DEBITEUR, 'Prénoms du débiteur')), lire(NOM_DEBITEUR)].join(' ').trim() : identites[lire(GESTION) || lire(SIREN_DEBITEUR)]?.nom || propose(cleChamp(RECAPITULATIF, 'Débiteur')) || lire(GESTION)}
        {plus(lireLignes(lire(cleChamp(AUTRES_DEBITEURS, "Débiteurs d'ordre 2 et suivants"))).length)}</Ligne>
      {(!type || etapeDe(CREANCIER)) && <Ligne nom="Créancier">{[lire(cleChamp(CREANCIER, 'Prénoms du créancier')), lire(NOM_CREANCIER)].join(' ').trim()}{plus(lireLignes(lire(cleChamp(AUTRES_CREANCIERS, "Créanciers d'ordre 2 et suivants"))).length)}</Ligne>}
      {type && etapeDe(BATEAU) && <Ligne nom="Bateau">{lire(NUMERO_BATEAU)}</Ligne>}
      {(!type || etapeDe(CREANCE)) && <Ligne nom="Montant">{lire(MONTANT) && montantLisible(lire(MONTANT), lire(MONNAIE))}</Ligne>}
      {decision === '' ? <>
        <Ligne nom="Inscrite le">{propose(cleChamp(RECAPITULATIF, "Date d'inscription")) || dateLisible(lire(DATE_INSCRIPTION))}</Ligne>
        <Ligne nom="Péremption">{propose(cleChamp(RECAPITULATIF, 'Péremption')) || (type && regle ? (regle.validite ? `${regle.validite} après l’inscription` : 'Sans date de péremption') : '')}</Ligne>
      </> : <Ligne nom="Suite">{decision === 'Réclamer' ? 'Réclamation' : decision === 'Refuser' ? 'Refus' : 'Mise en attente'}</Ligne>}
      {(decision === '' || propose(ARTICLES)) && <Ligne nom="Facturé">
        {(propose(ARTICLES) || lire(ARTICLES)) && <><ul>{lireArticles(lire(ARTICLES) || propose(ARTICLES)).map((a, i) => <li key={i} title={`Article ${a.code}`}>{a.libelle}{a.ht && <span>{a.ht}</span>}</li>)}</ul>
          {totalFacture(calcule?.message) && <b>Total : {totalFacture(calcule?.message)}</b>}</>}
      </Ligne>}
      {(decision === '' || propose(cleChamp(RECAPITULATIF, 'Éditions'))) && <Ligne nom="Documents">{propose(cleChamp(RECAPITULATIF, 'Éditions')) && <ul>{propose(cleChamp(RECAPITULATIF, 'Éditions')).split('\n').map((x) => <li key={x}>{x[0]!.toUpperCase() + x.slice(1)}</li>)}</ul>}</Ligne>}
    </dl>
  )
  const valider = async () => {
    if (occupe || !type) return
    const fautes: Record<string, string> = { ...controlerSaisies(etapes, saisies, decision === '') }
    const sansDebiteur = manque.find((x) => x.cle === GESTION)
    if (sansDebiteur) { delete fautes[DEBITEUR]; fautes[lire(HORS_RCS) === 'oui' ? NOM_DEBITEUR : GESTION] = 'Choisissez le débiteur.' }
    montrer(fautes)
    const n = Object.keys(fautes).length
    if (n > 0) { annoncer({ refus: aCorriger(n) }); return }
    poserOccupe(true)
    try {
      const r = await jouer({ type: 'Creer', groupe, ids: [], valeurs: remplies() }, refus('Valider', ': rien n’est inscrit, la saisie reste à l’écran'), () => { vider(); relire() })
      if (r?.fait) { poserFini({ message: r.message, editions: r.editions ?? [], recap }); annoncer(null); return }
      montrer(erreursDeChamps(r))
    } finally { poserOccupe(false) }
  }
  /** Une demande reçue ou commencee : ce qu'elle apporte remplit la saisie, et l'ecrivain propose le reste. */
  const reprendre = (apportees: Saisies) => {
    if (Object.entries(saisies).some(([c, v]) => v.trim() !== '' && v !== reprise[c])) {
      annoncer({ refus: 'Une saisie est commencée : validez-la ou effacez-la avant d’ouvrir une autre demande.' }); montrerDemandes(false)
      return
    }
    poserFini(null); rouges.poser({}); annoncer(null); montrerDemandes(false)
    poserSaisies({ ...apportees }); poserReprise({ ...apportees })
    if (enBase) void envoyerGeste(d, { type: 'Creer', groupe, ids: [], valeurs: apportees, verifier: true }).then((r) => {
      const neuves = Object.fromEntries(Object.entries(r?.propositions ?? {}).filter(([c]) => !(c in apportees) && !c.startsWith(RECAPITULATIF) && !c.startsWith(FACTURATION)))
      poserSaisies((avant) => ({ ...neuves, ...avant }))
    })
  }

  const enCours = lignes.filter((l) => !figee(l.etat) && (vue?.mode !== 'exemple')).length
  // « Par lot » : les inscriptions recues par flux, deja remplies, l'une apres l'autre ; la grille a coller (CINSM) reste a un clic.
  const mode = <ChoixMode parLot basculer={poserParLot} />
  const lot = <ModeParLot ouvert={parLot}>{d.parFlux && !aLaMain
    ? <EcranInscriptionsMasse descripteur={d.parFlux} saisie={<div className="rig-insm__modes rig-gestes-hauts">{mode}<button type="button" className="rig-insc__lien" onClick={() => poserALaMain(true)}>Saisir un lot à la main</button></div>} />
    : <SaisieParLot d={d} lues={lues} mode={<>{d.parFlux && <button type="button" className="rig-lm-outil" onClick={() => poserALaMain(false)}>Inscriptions reçues</button>}{mode}</>} />}</ModeParLot>
  if (parLot) return <ChoixDuDossier.Provider value={choix}>{null}{lot}</ChoixDuDossier.Provider>

  /** Un champ de l'etape, a son titre court ; une ville suit son code postal. */
  const champ = (e: MarcheEcranVue, c: ChampEcranVue, plus: { libelle?: string; changer?: (v: string) => void } = {}) => {
    const cle = cleChamp(e.titre, c.libelle), changer = plus.changer ?? ((v: string) => poser(e.titre === MENTION && v.trim() !== '' ? { [cle]: v, [MENTION_VISIBLE]: 'oui' } : { [cle]: v }))
    const codePostal = /^Ville(?! du RCS)/.test(c.libelle) ? cleChamp(e.titre, c.libelle.replace(/^Ville/, 'Code postal')) : null
    const libelle = plus.libelle ?? court(c.libelle)
    return (
      <div key={cle} data-cle={cle} className={c.type === 'Zone' || c.type === 'ListeEditable' ? 'rig-insc__large' : undefined}>
        {codePostal && e.champs.some((x) => cleChamp(e.titre, x.libelle) === codePostal)
          ? <ChampCommune libelle={libelle} codePostal={lire(codePostal)} valeur={lire(cle)} changer={changer} choisir={(ville, cp) => poser({ [cle]: ville, [codePostal]: cp })} erreur={rouges.erreurs[cle]} requis={!!c.obligatoire} />
          : <ChampSaisie champ={{ ...c, libelle }} valeur={lire(cle)} erreur={rouges.erreurs[cle]} changer={changer} invite={cle === MONNAIE ? 'Euro' : 'Choisir'} />}
      </div>
    )
  }
  const champsDe = (e: MarcheEcranVue, sauf: readonly string[] = []) => {
    const montres = e.champs.filter((c) => !sauf.includes(c.libelle))
    const cases = montres.filter((c) => c.type === 'Case'), autres = montres.filter((c) => c.type !== 'Case')
    return <>
      {autres.length > 0 && <div className="rig-insm__champs rig-bloc__champs">{autres.map((c) => champ(e, c))}</div>}
      {cases.length > 0 && <div className="rig-insc__cases">{cases.map((c) => champ(e, c))}</div>}
    </>
  }
  const parmi = (e: MarcheEcranVue, libelles: readonly string[]) => <div className="rig-insm__champs rig-bloc__champs">{e.champs.filter((c) => libelles.includes(c.libelle)).map((c) => champ(e, c))}</div>

  const debiteur = (e: MarcheEcranVue) => {
    const [gestion, siren] = [lire(GESTION).trim(), lire(SIREN_DEBITEUR).trim()]
    const matricule = parmi(e, ['Matricule employeur'])
    if (lire(HORS_RCS) === 'oui') {
      const physique = estPhysique(lire(CIVILITE_DEBITEUR))
      return <>
        <div className="rig-insc__tete"><b>Débiteur non inscrit au registre</b><button type="button" className="rig-lm-outil" onClick={() => poser(sansDebiteur(e))}>Chercher au registre</button></div>
        <ChoixPersonne nom="Le débiteur est" civilite={lire(CIVILITE_DEBITEUR)} changer={(c) => poser({ [CIVILITE_DEBITEUR]: c, ...(estPhysique(c) ? { [cleChamp(DEBITEUR, 'Forme juridique du débiteur')]: '' }
          : { [cleChamp(DEBITEUR, 'Prénoms du débiteur')]: '', [cleChamp(DEBITEUR, 'Date de naissance du débiteur')]: '', [cleChamp(DEBITEUR, 'Lieu de naissance du débiteur')]: '' }) })} />
        <div className="rig-insm__champs rig-bloc__champs">
          {e.champs.filter((c) => (physique ? ['Dénomination du débiteur', 'Prénoms du débiteur', 'Date de naissance du débiteur', 'Lieu de naissance du débiteur', 'SIREN'] : ['Dénomination du débiteur', 'Forme juridique du débiteur', 'SIREN']).includes(c.libelle))
            .map((c) => champ(e, c, c.libelle === 'Dénomination du débiteur' && physique ? { libelle: 'Nom' } : {}))}
        </div>
        {parmi(e, ['Adresse du débiteur', 'Code postal du débiteur', 'Ville du débiteur'])}
        {matricule}
      </>
    }
    if (gestion !== '' || siren !== '') return <>
      <CarteDebiteur gestion={gestion} siren={siren} identite={identites[gestion || siren]} retenir={(i) => retenir(gestion || siren, i)} changer={() => poser(sansDebiteur(e))} />
      {(rouges.erreurs[GESTION] ?? rouges.erreurs[SIREN_DEBITEUR]) && <p className="rig-insm__alerte" role="alert">{rouges.erreurs[GESTION] ?? rouges.erreurs[SIREN_DEBITEUR]}</p>}
      {matricule}
    </>
    return <div data-cle={GESTION}>
      <Recherche libelle="Chercher le débiteur" invite="Nom, SIREN ou numéro de gestion" procedure={REGISTRE} criteres={SANS_FILTRE} retenir={estDebiteur} rien="Aucune entreprise ne répond : vérifiez l’orthographe, ou saisissez un débiteur hors RCS."
                 choisir={(l, fiche) => {
                   const { gestion: g, ...i } = identiteDe(l, fiche)
                   if (g !== '') { retenir(g, i); poser({ [GESTION]: g }); return }
                   poser({ [HORS_RCS]: 'oui', ...Object.fromEntries(Object.entries(horsRcsDe(i)).map(([c, v]) => [cleChamp(DEBITEUR, { Nom: 'Dénomination du débiteur', SIREN: 'SIREN' }[c] ?? `${c} du débiteur`), v])) })
                 }} />
      {rouges.erreurs[GESTION] && <p className="rig-insm__alerte" role="alert">{rouges.erreurs[GESTION]}</p>}
      <div><button type="button" className="rig-insc__lien" onClick={() => poser({ [HORS_RCS]: 'oui' })}>Le débiteur n’est pas inscrit au registre : le saisir</button></div>
    </div>
  }
  const autres = (titre: string, contenu: (e: MarcheEcranVue, c: ChampEcranVue, cle: string) => ReactNode) => {
    const e = etapeDe(titre), c = e?.champs.find((x) => x.type === 'ListeEditable')
    if (!e || !c) return null
    const cle = cleChamp(titre, c.libelle), nombre = lireLignes(lire(cle)).length
    const ouverte = nombre > 0 || ouvertes.includes(titre)
    return (
      <div className="rig-insc__suivants" data-etape={titre} data-cle={cle}>
        {!ouverte ? <button type="button" className="rig-insc__lien" onClick={() => ouvrirEtape(titre)}>{titre === AUTRES_DEBITEURS ? 'Ajouter un autre débiteur' : 'Ajouter un autre créancier'}</button>
          : <><Intitule className="rig-kicker">{titre}</Intitule>{contenu(e, c, cle)}</>}
        {rouges.erreurs[cle] && <p className="rig-insm__alerte" role="alert">{rouges.erreurs[cle]}</p>}
      </div>
    )
  }
  const ajouterLigne = (cle: string, l: LigneEditable) => poser({ [cle]: ecrireLignes([...lireLignes(lire(cle)).filter((x) => Object.values(x).some((v) => (v ?? '') !== '')), l]) })
  const avecMatricule = etapeDe(DEBITEUR)?.champs.some((c) => c.libelle === 'Matricule employeur') ? ['Matricule employeur'] : []
  const autresDebiteurs = () => autres(AUTRES_DEBITEURS, (_e, c, cle) => (
    <Suivants champ={c} choix={choix} valeur={lire(cle)} changer={(v) => poser({ [cle]: v })} neuve="Ajouter un débiteur hors RCS"
              titre={(l, rang) => `${rang}e débiteur${(l['Numéro de gestion'] ?? '') !== '' ? ` : ${identites[l['Numéro de gestion']!]?.nom ?? `dossier ${l['Numéro de gestion']}`}` : (l['Nom'] ?? '') !== '' ? ` : ${l['Nom']}` : ', hors RCS'}`}
              colonnes={(l) => [...((l['Numéro de gestion'] ?? '') !== '' ? [] : estPhysique(l['Civilité']) ? ['Nom', 'Prénoms', 'Date de naissance', 'Lieu de naissance', 'SIREN', 'Adresse', 'Code postal', 'Ville']
                : ['Nom', 'Forme juridique', 'SIREN', 'Adresse', 'Code postal', 'Ville']), ...avecMatricule, "Commander l'état", ...(l["Commander l'état"] === 'oui' ? ['Joindre un Kbis', 'Certificat de non-faillite', "Types de l'état"] : [])]}
              avant={(l, changer, rang) => (l['Numéro de gestion'] ?? '') === '' && <ChoixPersonne nom={`Le ${rang}e débiteur est`} civilite={l['Civilité'] ?? ''} changer={(civilite) => changer(estPhysique(civilite)
                ? { Civilité: civilite, 'Forme juridique': '' } : { Civilité: '', Prénoms: '', 'Date de naissance': '', 'Lieu de naissance': '' })} />}
              ajouts={<Recherche libelle="Chercher un autre débiteur" invite="Nom, SIREN ou numéro de gestion" procedure={REGISTRE} criteres={SANS_FILTRE} retenir={estDebiteur} rien="Aucune entreprise ne répond à cette recherche."
                                 choisir={(l, fiche) => { const { gestion: g, ...i } = identiteDe(l, fiche); retenir(g, i); ajouterLigne(cle, g !== '' ? { 'Numéro de gestion': g } : horsRcsDe(i)) }} />} />
  ))
  const creancier = (e: MarcheEcranVue) => {
    const physique = estPhysique(lire(CIVILITE_CREANCIER))
    const de = (colonne: string) => cleChamp(CREANCIER, { Nom: 'Nom du créancier', Civilité: 'Civilité du créancier', Prénoms: 'Prénoms du créancier', "Nom d'usage": "Nom d'usage du créancier", SIREN: 'SIREN du créancier', Adresse: 'Adresse du créancier' }[colonne] ?? colonne)
    const domicile = ['Domicile élu', 'Adresse du domicile élu', 'Code postal du domicile élu', 'Ville du domicile élu']
    const elu = domicile.some((c) => lire(cleChamp(CREANCIER, c)) !== '') || ouvertes.includes('Domicile élu')
    return <>
      <Recherche libelle="Chercher un créancier répertorié" invite="Nom, abrégé ou SIREN d’un créancier habituel" procedure={REPERTOIRE_CREANCIERS} criteres={ACTIFS} rien="Aucun créancier répertorié : saisissez-le ci-dessous."
                 choisir={(l, fiche) => poser(Object.fromEntries(Object.entries(creancierDe(fiche, l, choix)).map(([c, v]) => [de(c), v ?? ''])))} />
      {lire(REPERTOIRE) !== '' && <p className="rig-insc__note">Créancier répertorié : l’inscription sera rattachée à ses autres inscriptions.</p>}
      <ChoixPersonne nom="Le créancier est" civilite={lire(CIVILITE_CREANCIER)} changer={(c) => poser({ [CIVILITE_CREANCIER]: c, [REPERTOIRE]: '', ...(estPhysique(c) ? { [cleChamp(CREANCIER, 'Forme juridique')]: '' }
        : { [cleChamp(CREANCIER, 'Prénoms du créancier')]: '', [cleChamp(CREANCIER, "Nom d'usage du créancier")]: '' }) })} />
      <div className="rig-insm__champs rig-bloc__champs">
        {e.champs.filter((c) => ['Nom du créancier', 'Prénoms du créancier', "Nom d'usage du créancier", 'SIREN du créancier', ...(physique ? [] : ['Forme juridique', 'Ville du RCS'])].includes(c.libelle))
          // Un autre nom n'est plus celui du repertoire.
          .map((c) => champ(e, c, cleChamp(CREANCIER, c.libelle) === NOM_CREANCIER ? { libelle: physique ? 'Nom' : 'Dénomination', changer: (v) => poser({ [NOM_CREANCIER]: v, [REPERTOIRE]: '' }) } : {}))}
        {e.champs.filter((c) => ['Adresse du créancier', 'Code postal', 'Ville'].includes(c.libelle)).map((c) => champ(e, c))}
      </div>
      {e.champs.some((c) => c.libelle === 'Domicile élu') && (elu ? parmi(e, domicile)
        : <div><button type="button" className="rig-insc__lien" onClick={() => ouvrirEtape('Domicile élu')}>Ajouter un domicile élu</button></div>)}
      {autres(AUTRES_CREANCIERS, (_x, c, cle) => (
        <Suivants champ={c} choix={choix} valeur={lire(cle)} changer={(v) => poser({ [cle]: v })} neuve="Ajouter un créancier non répertorié"
                  titre={(l, rang) => `${rang}e créancier${(l['Nom'] ?? '') !== '' ? ` : ${l['Nom']}` : ''}`} repliees={domicile}
                  colonnes={(l) => ['Nom', ...(estPhysique(l['Civilité']) ? ['Prénoms', "Nom d'usage", 'SIREN'] : ['Forme juridique', 'SIREN', 'Ville du RCS']), 'Adresse', 'Code postal', 'Ville', ...domicile]}
                  avant={(l, changer, rang) => <ChoixPersonne nom={`Le ${rang}e créancier est`} civilite={l['Civilité'] ?? ''} changer={(civilite) => changer({ 'Créancier répertorié': '', ...(estPhysique(civilite)
                    ? { Civilité: civilite, 'Forme juridique': '', 'Ville du RCS': '' } : { Civilité: '', Prénoms: '', "Nom d'usage": '' }) })} />}
                  ajouts={<Recherche libelle="Chercher un autre créancier répertorié" invite="Nom, abrégé ou SIREN" procedure={REPERTOIRE_CREANCIERS} criteres={ACTIFS} rien="Aucun créancier répertorié ne répond."
                                     choisir={(l, fiche) => ajouterLigne(cle, creancierDe(fiche, l, choix))} />} />
      ))}
    </>
  }
  /** Les documents : ceux d'office se decochent, les autres se cochent. */
  const editions = (e: MarcheEcranVue) => (
    <div className="rig-insc__cases">
      {e.champs.filter((c) => (decision !== '' ? DE_LA_DECISION.has(c.libelle) : !DE_LA_DECISION.has(c.libelle))).map((c) => {
        const cle = cleChamp(EDITIONS, c.libelle), office = /^Sans (.+)$/.exec(c.libelle)?.[1]
        if (!office) return champ(e, c)
        return <div key={cle} data-cle={cle}><ChampSaisie champ={{ ...c, libelle: office[0]!.toUpperCase() + office.slice(1) }} valeur={lire(cle) === 'oui' ? '' : 'oui'} changer={(v) => poser({ [cle]: v === 'oui' ? '' : 'oui' })} erreur={rouges.erreurs[cle]} /></div>
      })}
    </div>
  )
  const facturation = (e: MarcheEcranVue) => {
    const articles = lire(ARTICLES) !== ''
    return <>
      <div className="rig-insm__champs rig-bloc__champs">
        {[CLIENT, CLIENT_EXPEDITION].map((cle) => <div key={cle} data-cle={cle}><ChoixClient libelle={cle.split(' › ')[1]!} abrege={lire(cle).trim()} erreur={rouges.erreurs[cle]} changer={(v) => poser({ [cle]: v })} /></div>)}
      </div>
      <p className="rig-insc__note">Sans client, la facture va au créancier.</p>
      <div data-cle={ARTICLES}>
        {articles || !propose(ARTICLES) ? <ChoixArticles texte={lire(ARTICLES)} erreur={rouges.erreurs[ARTICLES]} changer={(v) => poser({ [ARTICLES]: v })} />
          : <button type="button" className="rig-lm-outil" onClick={() => poser({ [ARTICLES]: propose(ARTICLES) })}>Modifier les articles calculés</button>}
        {articles && <button type="button" className="rig-insc__lien" onClick={() => poser({ [ARTICLES]: '' })}>Revenir aux articles calculés</button>}
      </div>
      {parmi(e, ['Mode de paiement', 'Montant encaissé', 'N° de titre', 'Banque', 'Payeur'])}
      <div className="rig-insc__cases">{e.champs.filter((c) => c.type === 'Case').map((c) => champ(e, c))}</div>
    </>
  }
  const reclamation = (e: MarcheEcranVue) => <>
    <div className="rig-insm__choix" role="radiogroup" aria-label="Suite à donner" data-cle={LA_DECISION}>
      {([['', 'Inscrire'], ['Réclamer', 'Réclamer une pièce ou un paiement'], ['Mettre en attente', 'Mettre en attente'], ['Refuser', 'Refuser']] as const).map(([v, dit]) => (
        <label key={v} className={decision === v ? 'rig-insm__choisi' : undefined}><input type="radio" name="suite" checked={decision === v} onChange={() => poser({ [LA_DECISION]: v })} />{dit}</label>
      ))}
    </div>
    {decision !== '' ? <>{parmi({ ...e, champs: e.champs.map((c) => (c.libelle === 'Code du motif' && lire(DEMANDE_RSM) !== '' ? { ...c, listeDeCodes: 'motifsRsm' } : c)) }, ['Code du motif', 'Montant manquant', 'Motif', 'Date de réception'])}
      {decision === 'Refuser' && <div className="rig-insc__cases">{e.champs.filter((c) => c.type === 'Case').map((c) => champ(e, c))}</div>}</>
      : <><p className="rig-insc__note">Pour répondre à une réclamation, indiquez la date de réception de la réponse.</p>{parmi(e, ['Date de réception'])}</>}
  </>
  /** Le copropriétaire choisi devient le débiteur, ou le suivant s'il y en a déjà un ; ses champs sont ceux d'un débiteur suivant. */
  const debiteurDuBateau = (gestion: string, i: Identite, valeurs: LigneEditable) => {
    if (gestion !== '') retenir(gestion, i)
    const personne: LigneEditable = gestion !== '' ? { 'Numéro de gestion': gestion } : valeurs
    if (lire(GESTION) !== '' || lire(SIREN_DEBITEUR) !== '' || lire(NOM_DEBITEUR) !== '') {
      ouvrirEtape(AUTRES_DEBITEURS)
      ajouterLigne(cleChamp(AUTRES_DEBITEURS, "Débiteurs d'ordre 2 et suivants"), personne)
    } else poser(gestion !== '' ? { [GESTION]: gestion } : { [HORS_RCS]: 'oui', ...Object.fromEntries(Object.entries(valeurs).map(([c, v]) => [cleChamp(DEBITEUR, { Nom: 'Dénomination du débiteur', SIREN: 'SIREN' }[c] ?? `${c} du débiteur`), v ?? ''])) })
  }
  const contenu = (e: MarcheEcranVue) =>
    e.titre === BATEAU ? <div data-cle={NUMERO_BATEAU} className="rig-insc__bateau">
      <ChoixBateau navire={e.champs.some((c) => c.libelle === ETAT_NAVIRE)} numero={lire(NUMERO_BATEAU)} erreur={rouges.erreurs[NUMERO_BATEAU]} changer={(numero) => poser({ [NUMERO_BATEAU]: numero })} designer={debiteurDuBateau} />
      {champsDe(e, ['Numéro du bateau'])}
    </div> : e.titre === DEBITEUR ? <>{debiteur(e)}{autresDebiteurs()}</> : e.titre === CREANCIER ? creancier(e) : e.titre === EDITIONS ? editions(e) : e.titre === FACTURATION ? facturation(e) : e.titre === DECISION ? reclamation(e)
      : e.titre === INSCRIPTION ? champsDe(e, ["Type d'inscription"]) : e.titre === MENTION ? champsDe(e, ['Mention / Commentaire']) : champsDe(e)

  const cartes = [...etapes].filter((e) => e.titre !== AUTRES_DEBITEURS && e.titre !== AUTRES_CREANCIERS && (e.titre !== CREANCIER || e.champs.length > 0))
    .sort((a, b) => ORDRE.indexOf(a.titre) - ORDRE.indexOf(b.titre))
  const ouverte = (titre: string) => !REPLIEES.has(titre) || ouvertes.includes(titre) || sectionEnErreur(titre, rouges.erreurs)
  const familles = new Map(famillesDe(cartes.map((e) => TITRES[e.titre] ?? e.titre)).map((f, i) => [cartes[i]!.titre, f]))
  const blocsDe = (etapes: readonly MarcheEcranVue[]) => {
    const larges = blocsLarges(etapes.map((e) => ({ ...tailleDeSection(e), ...(EN_LARGE.has(e.titre) ? { liste: true } : A_DEUX.has(e.titre) ? { champs: 1, liste: false } : {}) })))
    return etapes.map((e, k) => {
      const titre = TITRES[e.titre] ?? e.titre, enErreur = sectionEnErreur(e.titre, rouges.erreurs)
      const faite = !manque.some((x) => x.cle === e.titre || x.cle.startsWith(`${e.titre} › `)) && (e.titre === DEBITEUR || sectionFaite(e, saisies))
      return (
        <section key={e.titre} data-etape={e.titre} className={`rig-bloc rig-lm-t-${familles.get(e.titre)!.teinte}${larges[k] ? ' rig-bloc--large' : ''}${enErreur ? ' rig-bloc--erreur' : ''}`} aria-label={titre}>
          {/* La consigne au survol du bandeau : ecrite sous chaque titre, elle prenait la place d'un rang de champs. */}
          <div className="rig-insc__titre rig-bloc__tete" title={e.consigne || undefined}><Vignette de={titre} /><b className="rig-bloc__titre">{titre}</b>
            {!REPLIEES.has(e.titre) && (faite ? <span className="rig-insc__faite">Complet</span> : !e.obligatoire && <span className="rig-insc__resume">Facultatif</span>)}</div>
          <div className="rig-bloc__corps">{rouges.erreurs[e.titre] && <p className="rig-insm__alerte" role="alert">{rouges.erreurs[e.titre]}</p>}{contenu(e)}</div>
        </section>
      )
    })
  }
  const repliees = cartes.filter((e) => REPLIEES.has(e.titre))
  const choisitUnType = !type || choisitType
  return (
    <ChoixDuDossier.Provider value={choix}><div className="rig-proc__corps rig-eg rig-insm rig-insc" data-forme="Inscription d'endettement" data-saisie-tenue ref={rouges.racine}
      onKeyDown={(e) => { if (e.ctrlKey && e.key === 'Enter') { e.preventDefault(); void valider() } }}>
      <section className="rig-zone rig-panneau rig-insc__saisie" aria-label="Saisie de l’inscription">
        <header className="rig-insc__barre rig-gestes-hauts">
          <ChoixMode parLot={false} basculer={poserParLot} />
          {type && !choisitUnType && !demandes && fini === null && <>
            <h2 className="rig-insc__type"><span className="rig-insc__note">Type d’inscription</span> {type.nom}</h2>
            <button type="button" className="rig-lm-outil" onClick={() => poserChoisitType(true)}>Changer de type</button>
          </>}
          <span className="rig-eg-espace" />
          <button type="button" className="rig-lm-outil" aria-pressed={demandes} onClick={() => montrerDemandes(!demandes)}>{demandes ? 'Revenir à la saisie' : `Demandes du greffe${enCours > 0 ? ` (${enCours} en cours)` : ''}`}</button>
          {Object.values(saisies).some((v) => v.trim() !== '') && !demandes && <button type="button" className="rig-lm-outil" onClick={() => { vider(); annoncer(null) }}>Effacer la saisie</button>}
        </header>
        <div className="rig-insc__defile">
          <Annonce texte={annonce} />
          {demandes ? <>
            {vue && <Provenance vue={vue} />}
            <TableLignes d={d} vue={vue} lignes={lignes.map((l) => ({ ...l, nom: nomDeDemande(l.nom, types) }))} total={lignes.length} ouvrir={(l) => {
              if (!l.id || vue === null || vue.mode === 'exemple' || vue.exemples.includes(l.groupe)) return
              if (!figee(l.etat) && l.saisies && Object.keys(l.saisies).length > 0) { reprendre(l.saisies); return }
              void lireEditions(l.id).then((editions) => { montrerDemandes(false); poserFini({ message: `${l.nom} — ${l.precisions}`, editions }) })
            }} />
          </> : fini ? <Faite fini={fini} nouvelle={() => { poserFini(null); annoncer(null) }} />
            : choisitUnType ? <ChoixType types={types} actuel={type} choisir={(t) => { poser({ [TYPE]: t.valeur }); poserChoisitType(false) }} />
              : <>
                <Mosaique>{blocsDe(cartes.filter((e) => !REPLIEES.has(e.titre)))}</Mosaique>
                <div className="rig-insc__plis" role="group" aria-label="Étapes facultatives">
                  {repliees.map((e) => {
                    const titre = TITRES[e.titre] ?? e.titre
                    const nombre = e.champs.filter((c) => lire(cleChamp(e.titre, c.libelle)).trim() !== '' && cleChamp(e.titre, c.libelle) !== TYPE).length
                    return (
                      <button key={e.titre} type="button" title={e.consigne || undefined} aria-expanded={ouverte(e.titre)}
                              className={`rig-insc__pli rig-lm-t-${familles.get(e.titre)!.teinte}${sectionEnErreur(e.titre, rouges.erreurs) ? ' rig-insc__pli--erreur' : ''}`}
                              onClick={() => { if (ouvertes.includes(e.titre)) poserOuvertes((avant) => avant.filter((t) => t !== e.titre)); else ouvrirEtape(e.titre) }}>
                        <Vignette de={titre} /><b>{titre}</b><span>{resume(e.titre, nombre, lire, decision)}</span>
                      </button>
                    )
                  })}
                </div>
                {repliees.some((e) => ouverte(e.titre)) && <Mosaique>{blocsDe(repliees.filter((e) => ouverte(e.titre)))}</Mosaique>}
              </>}
        </div>
      </section>

      <aside className="rig-zone rig-panneau rig-insc__recap" aria-label="Récapitulatif">
        <Intitule className="rig-kicker">Récapitulatif de l’inscription</Intitule>
        {fini?.recap ?? recap}
        {fini === null && type && <div className="rig-insc__etat" role="status">
          {manque.length > 0 ? <><b>Il manque</b><ul>{manque.map((x) => <li key={x.cle}><button type="button" className="rig-insc__lien" onClick={() => aller(x.cle)}>{x.dit}</button></li>)}</ul></>
            : refusees.length > 0 ? <><b className="rig-insm__alerte">À corriger</b><ul>{refusees.map(([cle, message]) => <li key={cle}><button type="button" className="rig-insc__lien" onClick={() => aller(cle)}>{message}</button></li>)}</ul></>
              : !enBase ? <span>Le greffe n’est pas joignable : le calcul reprendra avec la connexion.</span>
                : !aJour ? <EnCours>Calcul de la péremption et des frais…</EnCours>
                  : calcule?.controlesPasses ? <b className="rig-insc__faite">Tout est prêt.</b> : <span className="rig-insm__alerte">{calcule?.message ?? 'Le calcul n’a pas abouti : réessayez.'}</span>}
          {aJour && propose(cleChamp(RECAPITULATIF, 'À vérifier')) && <><b>À vérifier</b><ul>{propose(cleChamp(RECAPITULATIF, 'À vérifier')).split('\n').map((x) => <li key={x}>{x}</li>)}</ul></>}
        </div>}
        <footer className="rig-gestes-hauts">
          <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={occupe || !type || fini !== null || demandes} onClick={() => void valider()}>{VALIDER[decision] ?? VALIDER['']}</button>
          {occupe ? <EnCours>Enregistrement…</EnCours> : <span>Ctrl+Entrée</span>}
        </footer>
      </aside>
    </div>{lot}</ChoixDuDossier.Provider>
  )
}

const SANS_FILTRE = {}, ACTIFS = { État: 'Actif' }
const plus = (n: number) => (n > 0 ? ` et ${n} autre${n > 1 ? 's' : ''}` : '')
const dateLisible = (d: string) => { const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(d); return m ? `${m[3]}/${m[2]}/${m[1]}` : d || 'Date du jour' }
/** Aucun debiteur : tous les champs de l'etape vides, sauf le matricule. */
const sansDebiteur = (e: MarcheEcranVue): Saisies => Object.fromEntries(e.champs.filter((c) => c.libelle !== 'Matricule employeur').map((c) => [cleChamp(e.titre, c.libelle), '']))

function resume(titre: string, nombre: number, lire: (cle: string) => string, decision: string): string {
  if (titre === INSCRIPTION && nombre === 0) return 'Date du jour'
  if (titre === EDITIONS) return nombre === 0 ? 'Documents habituels' : 'Documents modifiés'
  if (titre === FACTURATION) return lire(ARTICLES) !== '' ? 'Articles modifiés' : nombre === 0 ? 'Calculée' : 'Complétée'
  if (titre === "Commande d'état") return lire(cleChamp(titre, "Commander un certificat d'endettement")) === 'oui' ? 'Commandé' : 'Aucun'
  if (titre === DECISION) return decision !== '' ? 'Décision prise' : 'Réclamer, mettre en attente ou refuser'
  return nombre === 0 ? 'Rien à signaler' : `${nombre} champ${nombre > 1 ? 's' : ''} rempli${nombre > 1 ? 's' : ''}`
}

function Ligne({ nom, children }: { nom: string; children?: ReactNode }) {
  const vide = [children].flat().every((x) => !x)
  return <div><dt>{nom}</dt><dd>{vide ? <span className="rig-insc__vide">à venir</span> : children}</dd></div>
}

/** Le debiteur choisi, tel que le registre le connait ; apporte par une demande, il se relit par son numero. */
function CarteDebiteur({ gestion, siren, identite, retenir, changer }: { gestion: string; siren: string; identite: Identite | undefined; retenir: (i: Identite) => void; changer: () => void }) {
  const cherche = gestion || siren
  const garder = useRef(retenir)
  garder.current = retenir
  const relire = useCallback(async (actuel: () => boolean) => {
    const v = await chercher(REGISTRE, cherche, {})
    const l = v.mode === 'exemple' ? undefined : v.lignes.find((x) => x.groupe === 'Dossier RCS' && !!x.id && sansEspace(x.precisions).toUpperCase().includes(sansEspace(cherche).toUpperCase()))
    if (!l || !actuel()) return
    const lue = identiteDe(l, await lireFiche(REGISTRE, l.groupe, l.id!))
    if (actuel()) garder.current(lue)
  }, [cherche])
  useEffect(() => {
    if (identite) return
    let vivant = true
    relire(() => vivant).catch(() => {})
    return () => { vivant = false }
  }, [identite, relire])
  return (
    <div className="rig-insc__choisi">
      <div><b>{identite?.nom ?? `Dossier ${cherche}`}</b>
        <span>{[gestion && `Dossier ${gestion}`, identite?.siren && `SIREN ${identite.siren}`].filter(Boolean).join(' · ')}</span>
        {identite?.adresse && <span>{identite.adresse}</span>}
        {identite?.radie && <span className="rig-insm__alerte">Ce dossier est radié.</span>}</div>
      <button type="button" className="rig-lm-outil" onClick={changer}>Changer de débiteur</button>
    </div>
  )
}

/** LE TYPE, EN PREMIER : les plus courants avec ce qu'ils publient, les autres par ordre alphabetique. */
function ChoixType({ types, actuel, choisir }: { types: readonly TypeInscription[]; actuel: TypeInscription | undefined; choisir: (t: TypeInscription) => void }) {
  const courants = Object.keys(TYPES_COURANTS).flatMap((c) => types.filter((t) => t.code === c))
  const autres = types.filter((t) => !(t.code in TYPES_COURANTS)).sort((a, b) => a.nom.localeCompare(b.nom, 'fr'))
  return (
    <div className="rig-insc__types" role="group" aria-label="Type d’inscription">
      <h2>Quelle inscription voulez-vous prendre ?</h2>
      <div className="rig-insc__tuiles">{courants.map((t) => <button key={t.code} type="button" aria-pressed={t.code === actuel?.code} onClick={() => choisir(t)}><b>{t.nom}</b><span>{TYPES_COURANTS[t.code]}</span></button>)}</div>
      {autres.length > 0 && <><Intitule className="rig-kicker">Les autres inscriptions</Intitule>
        <div className="rig-insc__autres">{autres.map((t) => <button key={t.code} type="button" aria-pressed={t.code === actuel?.code} onClick={() => choisir(t)}>{t.nom}</button>)}</div></>}
    </div>
  )
}

type Fini = { message: string; editions: EditionGesteVue[]; recap?: ReactNode }

/** L'inscription ecrite : son numero, ce que l'ecrivain a fait et les documents a ouvrir. */
function Faite({ fini, nouvelle }: { fini: Fini; nouvelle: () => void }) {
  const numero = /^Inscription (\S+)/.exec(fini.message)?.[1], suite = /^(Réclamation|Refus|Mise en attente)\b/.exec(fini.message)?.[1]
  return (
    <section className="rig-insc__faite-carte" aria-label="Demande enregistrée">
      <div role="status"><h2>{numero ? `Inscription ${numero} enregistrée` : suite ? `${suite} enregistré${suite === 'Refus' ? '' : 'e'}` : 'Demande enregistrée'}</h2></div>
      <ul>{suiteEcrite(fini.message).map((x) => <li key={x}>{x}</li>)}</ul>
      <TableauEditionsGeste editions={fini.editions} />
      <div><button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={nouvelle}>Nouvelle inscription</button></div>
    </section>
  )
}

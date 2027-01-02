// FORME « SAISIE » : creer un objet (une instance, une procedure collective, un depot, une creance). Un enchainement
// d'etapes y est legitime -- la fiche RIG v2 cree en plusieurs ecrans --, mais chaque etape porte de VRAIS champs
// (texte, date, liste, case), pas des puces, et on la parcourt librement par la frise. Creer controle les etapes
// obligatoires de la fiche. Sous le formulaire, les saisies du greffe (les lignes) en liste moderne.
// LA MOSAÏQUE (/draft du 29/12/2026, conv-3290, proposition 4 choisie par l'utilisateur) : tout le formulaire se voit, les sections en
// blocs teintes par famille, les petites deux par deux. La liste de gauche y mene et leur bloc se surligne ; elle suit le defilement et le
// curseur (morceaux communs : composants/Mosaique.tsx, blocs.ts, useMosaique.ts). « Prochain champ » (useProchainChamp.ts) mene au
// premier champ exige encore vide, Entree au champ suivant. L'etape « courante » est le bloc surligne : elle ne cache plus les autres.
// Creer va a l'ecrivain de la procedure (type Creer, les champs remplis) ; cree, la saisie se vide et la liste est relue
// (plan « RIG v3 100 % fonctionnel », lot 2). Sans ecrivain ou sans serveur : « Demonstration », la saisie reste.
// LES CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026) : Creer controle d'abord chaque etape -- un champ exige vide, un format faux
// (controlerSections), une etape obligatoire sans aucun champ rempli (manquantes) -- et met chaque fautif en rouge avec son message,
// l'etape marquee dans la frise ; la saisie va a la PREMIERE etape en erreur, l'agent sur son premier champ. Rien ne part. Refuse par
// l'ecrivain : ses champs en rouge de meme. « Vérifier » joue les formats puis ceux de l'ecrivain (un champ exige vide part : il propose
// ce qu'il calcule ; s'il reste vide, il est en rouge), sans rien creer.
// PAR LOT (lot 2 du plan-0b5d53ce, 03/12/2026) : une Saisie que son descripteur n'en exclut pas (d.parLot) offre « Un dossier | Par lot » ;
// par lot, SaisieParLot.tsx (une grille, une ligne par dossier) joue le MEME ecrivain ligne par ligne. La liste du greffe lui est passee.
// CE QUE L'ECRIVAIN CALCULE (lot 3 du plan-0b5d53ce, 03/12/2026) : un « Vérifier » qui passe rend ce que l'ecrivain a calcule avant
// d'ecrire (ResultatGeste.Propositions -- les articles de la facture d'un depot, son client), pose dans les champs restes vides, que
// l'agent modifie avant « Créer », comme le tableau de facturation de RIG v2. Une valeur proposee depend des etapes qui la precedent :
// changer un champ d'une etape anterieure retire celles que l'agent n'a pas touchees (« Vérifier » les recalcule ; vides, « Créer »
// facture ce que l'ecrivain calcule alors).
// PRE-REMPLI ET RECAPITULATIF (lot 5 du plan-0b5d53ce, 03/12/2026) : RIG v2 pre-remplit sa fiche (la date d'arrivee, l'exercice non depose
// qu'il coche d'office : PROC_DCA.cs:837-850) et montre, une fois la saisie validee, son recapitulatif en lecture seule et le tableau des
// editions. En quittant la premiere etape remplie (« Suivant », la frise), la saisie demande en silence a l'ecrivain ce qu'il propose
// (un « Vérifier », ResultatGeste.Propositions) et en remplit les champs restes vides ; un refus qui propose fait de meme. Creee, la saisie
// laisse son recapitulatif (ce qui a ete saisi, le message, les editions mises dans la file) jusqu'a « Nouvelle saisie ».
// LE PROGRAMME ROUVERT (22/12/2026, conv-3081) : la saisie revient avec son etape, le mode « Par lot » et ce que l'ecrivain avait propose
// (useRepere) ; un fichier choisi, non (sansFichiers). Le recapitulatif est un compte rendu : il n'est pas garde.

// fix-ok: deplacement sans changement de rendu (lot 8 du plan-0b5d53ce, 04/12/2026) -- mesure par le controle final : la File « Intégrer
// les créances » ne montrait pas les avis qu'elle met dans la file (r12\c3.png) ; le tableau des editions du recapitulatif sort dans
// TableauEditionsGeste.tsx pour que la File s'en serve, une seule copie.

import { useEffect, useRef, useState } from 'react'
import { useBrouillon, useRepere } from '../../brouillons'
import { appeler } from '../../pont'
import { PdfDuGreffe } from './PdfDuGreffe'
import { useProchainChamp } from './useProchainChamp'
import { TableauEditionsGeste } from './TableauEditionsGeste'
import { lireLignes } from './ListeEditable'
import { ChoixDUnAutreDossier, InscritsDuDossier } from './InscritsDuDossier'
import { etapesSelon, regleChoisie, saisiesMontrees } from './etapesSelon'
import { ChoixDuDossier, caseDeLigne, casesDeTrop, useChoixDuDossier } from './choixDuDossier'
import { EnteteListe, ListeModerne, PiedListe } from '../../composants/ListeModerne'
import type { DescripteurEcranVue } from '../../plan/types'
import { auSingulier,
  SAISIES,
  Annonce, Provenance, Sections, TableLignes, aCorriger, cleChamp, controlerSaisies, controlerSections, envoyerGeste, erreursDeChamps, etatDeSection,
  partiesDe, refus, sansFichiers, sectionEnErreur, sectionFaite, useAnnonce, useErreurs, useGeste, useLignes, useSaisiesDeDepart, versLaBase, type EditionGesteVue, type Erreurs,
  type ResultatGesteVue, type Saisies,
} from './commun'
import { ChoixMode, ModeParLot, SaisieParLot } from './SaisieParLot'
import { Dca, PanneauAnalyseDca, panneauAnalyseDca, saisiesReclamation } from '../analyseDca/PanneauAnalyseDca'
import { blocsLarges, famillesDe, tailleDeSection } from '../../composants/blocs'
import { CadreDefilant, Parcours, SectionsAGauche } from '../../composants/Mosaique'
import { useMosaique } from '../../composants/useMosaique'
import { Intitule } from '../../composants/Vignette'

export function FormeSaisie({ d }: { d: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const { vue, lignes, relire } = lues
  const [saisies, poserSaisies] = useBrouillon<Saisies>('saisie', useSaisiesDeDepart(), { ...SAISIES, jamaisGarde: sansFichiers(d.sections) })
  // CE QUI EST INSCRIT AU DOSSIER (lot 16 du plan-30d57fd7) : lu des que la demande ou le dossier est connu, montre en tete des etapes qui le modifient.
  const choix = useChoixDuDossier(d, saisies[cleChamp('Demande reçue', 'N° de la demande')] ?? '', saisies[cleChamp('Dossier RCS', 'Numéro de gestion')] ?? '')
  // Ce que montre et exige la valeur choisie (d.regleSelon : le type d'une inscription) ; sans regle, toutes les etapes du descripteur.
  const toutes = partiesDe(d)
  const etapes = etapesSelon(toutes, regleChoisie(d, choix, (k) => saisies[k]), (k) => saisies[k])
  const [etapeGardee, poserCourante] = useRepere('étape', 0)
  // Une version de l'ecran peut avoir moins d'etapes que celle qui a garde la saisie.
  const courante = Math.min(etapeGardee, Math.max(etapes.length - 1, 0))
  const [annonce, annoncer] = useAnnonce()
  const jouer = useGeste(d, vue, annoncer)
  const rouges = useErreurs()
  const [parLot, poserParLot] = useRepere('par lot', false)
  // Les valeurs posees par « Vérifier » (ResultatGeste.Propositions), telles qu'elles ont ete posees.
  const [proposees, poserProposees] = useRepere<Saisies>('valeurs proposées', {})
  // Ce que la ligne ouverte a apporte (« reprendre ») : ce n'est pas une saisie de l'agent.
  const [reprise, poserReprise] = useRepere<Saisies>('ligne reprise', {})
  // Le bouton « Validation rapide » de la ligne ouverte (LigneLue.Rapide) : la cle du champ que le geste porte ; vide, pas de bouton.
  const [rapide, poserRapide] = useRepere('validation rapide', '')
  // Le recapitulatif de la derniere saisie creee (lecture seule), jusqu'a « Nouvelle saisie ».
  const [recap, poserRecap] = useState<{ saisies: Saisies; message: string; editions: EditionGesteVue[] } | null>(null)
  const etape = etapes[courante]

  // Une etape est en erreur quand l'un de ses champs l'est, ou elle-meme (obligatoire, rien de rempli).
  const enErreur = sectionEnErreur
  // Les erreurs posees, et la saisie menee a la premiere etape fautive (l'agent sur son premier champ : useErreurs).
  const montrer = (e: Erreurs) => {
    rouges.poser(e)
    const premiere = etapes.findIndex((x) => enErreur(x.titre, e))
    if (premiere >= 0) mosaique.mener(premiere, false)
  }
  // Les controles avant l'envoi : chaque champ de chaque etape, puis la regle de la fiche RIG v2 -- une etape obligatoire sans aucun
  // champ rempli, en rouge sur l'etape quand aucun de ses champs n'est exige (sinon ce champ le dit deja).
  // UNE DECISION N'EST PAS UNE VALIDATION (lot 11 du plan-0b5d53ce, 03/12/2026) : « Réclamer », « Refuser » ou « Mettre en attente » une
  // demande (la Décision de l'etape « Réclamation ou refus » des depots et des formalites, ReclamationRefusV2.cs) n'enregistre pas l'objet,
  // et RIG v2 l'admet a toute etape de la saisie (ULT_1ACTREPR.cls) : seuls les formats se controlent avant l'envoi, l'ecrivain met en rouge
  // ce qui lui manque. Sinon l'agent devait remplir toute la formalite pour la reclamer (mesure : banc EcransGeneresCheck, PROC_IMMAT).
  // fix-ok: cause mesurée (banc EcransGeneresCheck, 04/12/2026) : un refus de notification CFEC (PROC_NPC) n'enregistre pas la procédure
  // (PROC_NPC.cs:158-164, DoValider -> Refuser ; consigne de l'étape « l'étape reste vide ») : ses champs exigés ne bloquent pas l'envoi.
  const decisionPrise = (v: Saisies) =>
    (v[cleChamp('Réclamation ou refus', 'Décision')] ?? '').trim() !== '' || (v[cleChamp('Notification CFEC', 'Décision')] ?? '') === 'Refuser'
  // Les controles avant l'envoi d'un jeu de valeurs : les saisies (« Créer »), ou les saisies plus ce que l'ecrivain propose (« Vérifier »).
  const controlerAvec = (v: Saisies): Erreurs => controlerSaisies(etapes, v, !decisionPrise(v))
  const controler = (): Erreurs => controlerAvec(saisies)
  const remplies = () => Object.fromEntries(Object.entries(saisiesMontrees(toutes, etapes, saisies)).filter(([, v]) => v.trim() !== ''))
  const bloque = (prefixe = ''): boolean => {
    const e = controler()
    montrer(e)
    const n = Object.keys(e).length
    if (n > 0) annoncer({ refus: `${prefixe}${aCorriger(n)}` })
    return n > 0
  }

  // Ce que l'ecrivain propose (ResultatGeste.Propositions) remplit les champs restes vides, et leur retire le rouge.
  const proposer = (r: ResultatGesteVue | null) => {
    const p = r?.propositions ?? {}
    const cles = Object.keys(p).filter((c) => (saisies[c] ?? '').trim() === '')
    if (cles.length === 0) return
    poserSaisies((avant) => ({ ...avant, ...Object.fromEntries(cles.filter((c) => (avant[c] ?? '').trim() === '').map((c) => [c, p[c]!])) }))
    poserProposees((avant) => ({ ...avant, ...Object.fromEntries(cles.map((c) => [c, p[c]!])) }))
    rouges.retirer(...cles, ...cles.map((c) => c.split(' › ')[0]!))
  }
  // UN OBJET RECU, A TRAITER (lot 7 du plan-9ec7f16d) : sa ligne apporte ce que RIG v2 remplit en l'ouvrant (LigneLue.Saisies : la demande d'un document du coffre-fort, sa procedure,
  // son evenement) ; l'ecrivain propose le reste. Une saisie deja commencee n'est pas effacee : l'agent la termine ou la vide d'abord.
  const reprendre = (apportees: Saisies, cleRapide = '') => {
    if (Object.entries(saisies).some(([c, v]) => v.trim() !== '' && v !== reprise[c] && v !== proposees[c])) {
      annoncer({ refus: 'Une saisie est commencée : terminez-la, ou videz ses champs, avant d’ouvrir une autre ligne.' })
      remonter()
      return
    }
    annoncer(null)
    ouvrirSaisie(apportees, cleRapide)
    remonter()
  }
  // La liste des saisies est sous le formulaire : ce qu'une ligne ouvre se montre au-dessus, hors de vue sans cela.
  const remonter = () => { if (rouges.racine.current) rouges.racine.current.scrollTop = 0 }
  // Une demande deja enregistree, en lecture seule : le refus et les champs en rouge de la saisie commencee ne la concernent pas.
  const ouvrirFiche = (message: string, editions: EditionGesteVue[]) => {
    annoncer(null); rouges.poser({})
    poserRecap({ saisies: {}, message, editions })
    remonter()
  }
  const ouvrirSaisie = (apportees: Saisies, cleRapide: string) => {
    poserRecap(null); rouges.poser({}); poserRapide(cleRapide); mosaique.mener(0)
    poserSaisies({ ...apportees }); poserReprise({ ...apportees }); poserProposees({})
    const g = { type: 'Creer' as const, groupe: d.groupes[0] ?? d.titre, ids: [], valeurs: apportees, verifier: true }
    if (versLaBase(vue, g)) void envoyerGeste(d, g).then((r) => {
      const neuves = Object.fromEntries(Object.entries(r?.propositions ?? {}).filter(([c]) => !(c in apportees)))
      poserSaisies((avant) => ({ ...neuves, ...avant })); poserProposees(neuves)
    })
  }
  // En silence : ce que RIG v2 pre-remplit une fois la premiere etape remplie (un « Vérifier » dont seules les propositions servent).
  // Le curseur et le defilement passent souvent de la premiere section aux autres : une seule demande par jeu de valeurs.
  const demandees = useRef('')
  const preremplir = () => {
    const premiere = etapes[0]
    if (!premiere || !sectionFaite(premiere, saisies)) return
    const valeurs = JSON.stringify(premiere.champs.map((c) => saisies[cleChamp(premiere.titre, c.libelle)] ?? ''))
    if (valeurs === demandees.current) return
    demandees.current = valeurs
    const g = { type: 'Creer' as const, groupe: d.groupes[0] ?? d.titre, ids: [], valeurs: remplies(), verifier: true }
    if (versLaBase(vue, g)) void envoyerGeste(d, g).then(proposer)
  }
  // « VALIDATION RAPIDE » (RIG v2, FORM_DCA.cs:275-300) : le geste porte la cle du bouton, le serveur complete les dates ; la saisie suivante
  // s'ouvre aussitot. Les champs exiges encore vides ne la bloquent pas : c'est le serveur qui les remplit ou les refuse.
  const validerRapide = () => {
    void jouer({ type: 'Creer', groupe: d.groupes[0] ?? d.titre, ids: [], valeurs: { ...remplies(), [rapide]: 'oui' } },
      refus('Validation rapide', ': rien n’est enregistré, la saisie reste à l’écran'), relire).then((r) => {
      if (!r?.fait) { montrer(erreursDeChamps(r)); return }
      if (r.suivante) { ouvrirSaisie(r.suivante.saisies, rapide); return }
      poserSaisies({}); poserProposees({}); poserRapide(''); poserRecap({ saisies: remplies(), message: r.message, editions: r.editions ?? [] })
    })
  }
  const creer = () => {
    if (bloque()) return
    const valeurs = remplies()
    void jouer({ type: 'Creer', groupe: d.groupes[0] ?? d.titre, ids: [], valeurs },
      refus('Créer', ': rien n’est créé dans la base, la saisie reste à l’écran'),
      () => { poserSaisies({}); poserProposees({}); poserRapide(''); demandees.current = ''; poserCourante(0); relire() }).then((r) => {
      if (r?.fait) { poserRecap({ saisies: valeurs, message: r.message, editions: r.editions ?? [] }); return }
      montrer(erreursDeChamps(r))
      proposer(r)
    })
  }
  // Ce que l'ecrivain remplirait : les saisies, plus ses propositions pour les champs restes vides (ce que « proposer » pose).
  const apresPropositions = (r: ResultatGesteVue | null): Saisies => {
    const p = r?.propositions ?? {}
    return { ...saisies, ...Object.fromEntries(Object.entries(p).filter(([c]) => (saisies[c] ?? '').trim() === '')) }
  }
  // « Vérifier » : seuls les formats se controlent avant l'envoi ; un champ exige vide part quand meme, pour que l'ecrivain propose ce qu'il
  // calcule (PROC_NPC : le nom de l'affaire ; « Vérifier » est le geste de RIG v2 qui le pose). Rien n'est cree, la saisie reste. Apres sa
  // reponse, un champ exige qui reste vide (ni propose, ni refuse) passe en rouge avec son message, comme avant, et l'annonce le compte.
  // fix-ok: cause mesurée (VerifierSaisieChampsRouges.test.tsx, rouge sur 2a442e8 : « Vérifier » n'a plus rougi un champ exigé vide dans un
  // écran de saisie qui ne propose rien) : le contrôle de présence se refait après la réponse, sur ce que l'écrivain propose.
  const verifier = () => {
    const formats = controlerSections(etapes, (s, c) => ({ valeur: saisies[cleChamp(s.titre, c.libelle)] ?? '', saisie: true }), false)
    montrer(formats)
    const n = Object.keys(formats).length
    if (n > 0) { annoncer({ refus: `Vérification : ${aCorriger(n)}` }); return }
    void jouer({ type: 'Creer', groupe: d.groupes[0] ?? d.titre, ids: [], valeurs: remplies(), verifier: true },
      refus('Vérifier', ': rien n’est vérifié dans la base')).then((r) => {
        const e = { ...controlerAvec(apresPropositions(r)), ...erreursDeChamps(r) }
        montrer(e)
        const nombre = Object.keys(e).length
        if (nombre > 0) annoncer({ refus: `Vérification : ${nombre} ${nombre > 1 ? 'erreurs' : 'erreur'} à corriger, en rouge. Rien n’est créé.` })
        proposer(r)
      })
  }
  // Une personne ajoutee dans une liste coche la case de sa fonction (un gerant : « Modification des dirigeants ») ; la derniere retiree la decoche.
  const changerEtCocher = (cle: string, v: string) => {
    changer(cle, v)
    const e = toutes[rang(cle)]
    const champ = e?.champs.find((c) => cleChamp(e.titre, c.libelle) === cle)
    if (!choix || !e || champ?.type !== 'ListeEditable') return
    const cases = (texte: string) => [...new Set(lireLignes(texte).map((l) => caseDeLigne(champ, l, choix.listes)).filter((c): c is string => !!c))]
    const voulues = cases(v)
    for (const c of voulues) if ((saisies[cleChamp(e.titre, c)] ?? '') !== 'oui') changer(cleChamp(e.titre, c), 'oui')
    const lire = (k: string) => (k === cle ? v : saisies[k] ?? '')
    for (const [k, x] of Object.entries(casesDeTrop(e, lire, choix, cases(saisies[cle] ?? '')))) changer(k, x)
  }
  const rang = (cle: string) => toutes.findIndex((e) => e.titre === cle.split(' › ')[0])
  const changer = (cle: string, v: string) => {
    // Les valeurs proposees des etapes SUIVANTES, que l'agent n'a pas modifiees, sont perimees : elles se retirent.
    const perimees = Object.keys(proposees).filter((c) => rang(c) > rang(cle))
    poserSaisies((avant) => {
      const apres: Record<string, string> = { ...avant, [cle]: v }
      for (const c of perimees) if (apres[c] === proposees[c]) delete apres[c]
      return apres
    })
    if (perimees.length > 0) poserProposees((avant) => Object.fromEntries(Object.entries(avant).filter(([c]) => !perimees.includes(c))))
    rouges.retirer(cle, cle.split(' › ')[0]!)
  }

  // L'ANALYSE DU DEPOT (plan-d1e0a60a, lot 5) : sous l'etape « Pièces jointes » d'un DCA dematerialise, le panneau de l'analyse prouvee.
  // « Réclamer avec ces motifs » pose la decision, le motif et le flux analyse dans l'etape « Réclamation ou refus » et y mene l'agent :
  // rien n'est envoye, il choisit le code du motif et enregistre par « Créer » ; sans decision, « Créer » valide le depot comme avant.
  // Pas tant que l'agent est dans « Dossier RCS » : chaque caractere du numero lancerait une lecture.
  const analyseDca = etape?.titre === Dca.numero.split(' › ')[0] ? null : panneauAnalyseDca(d, etapes.find((e) => e.titre === Dca.etapePieces), saisies)
  const reclamerAvec = (texte: string, idFlux: number) => {
    for (const [cle, v] of Object.entries(saisiesReclamation(texte, idFlux))) changer(cle, v)
    const k = etapes.findIndex((e) => e.titre === Dca.etapeReclamation)
    if (k >= 0) mosaique.mener(k)
    annoncer('Décision « Réclamer » et motif préremplis depuis l’analyse : choisissez le code du motif, relisez, puis « Créer ». Rien n’est encore enregistré.')
  }

  const familles = famillesDe(etapes.map((e) => e.titre))
  // Le recapitulatif a la place de la saisie : les etapes cochees sont les siennes, rien n'y est a remplir.
  const etats = etapes.map((e) => (recap === null ? etatDeSection(e, saisies) : { faite: sectionFaite(e, recap.saisies), reste: 0, dit: '' }))
  const restent = etats.reduce((n, e) => n + e.reste, 0)
  const mosaique = useMosaique({
    nombre: etapes.length, courante,
    choisir: (k) => {
      if (courante === 0 && k > 0) preremplir()
      if (k !== courante) poserCourante(k)
    },
  })
  const prochain = useProchainChamp({ etapes, saisies, courante, mosaique })
  // Le focus sur le premier rouge (useErreurs) defile aussi l'ecran : le formulaire y revient en entier, sa liste et son pied visibles.
  const { recadrer } = mosaique
  useEffect(() => { if (rouges.tour > 0) recadrer() }, [rouges.tour, recadrer])

  // LE DOCUMENT RECU AU COFFRE-FORT (PROC_DCOFFRE, OPE_DCOFFRE.cs) : l'agent le lit avant de l'accepter ou de le refuser ; l'ouvrir coche « Document consulté », comme « Vu » dans RIG v2.
  const demandeRecue = d.documentAConsulter ? (saisies[cleChamp('Document reçu', 'N° de la demande')] ?? '').trim() : ''
  const [lecture, lireDocument] = useState<string | null>(null)
  if (lecture !== null)
    return <PdfDuGreffe titre={`Document reçu · ${lecture}`} methode="EcranGenere.DocumentCoffre" arguments={[lecture]} retour={() => lireDocument(null)} libelleRetour="Retour au dépôt"
                        indisponible="Le PDF du document est indisponible." coupe="Impossible de lire le document. Vérifiez la connexion au greffe."
                        ouvert={() => poserSaisies((avant) => ({ ...avant, [cleChamp('Document reçu', 'Document consulté')]: 'oui' }))} />

  const lotOffert = d.parLot !== false
  const lot = lotOffert && <ModeParLot ouvert={parLot}><SaisieParLot d={d} lues={lues} mode={<ChoixMode parLot basculer={poserParLot} />} /></ModeParLot>
  // Par lot, chaque ligne a son dossier : les listes de codes seules servent aux champs communs.
  if (lotOffert && parLot) return <ChoixDuDossier.Provider value={choix && { ...choix, dossier: null, inscrits: {} }}>{null}{lot}</ChoixDuDossier.Provider>
  return (
    <ChoixDuDossier.Provider value={choix}><div className="rig-proc__corps rig-eg" data-forme="Saisie" ref={rouges.racine}>
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre} synthese={recap !== null ? 'Enregistré, en lecture seule' : restent > 0 ? <><b>{restent}</b> {restent > 1 ? 'champs requis restent' : 'champ requis reste'}</> : 'Rien de requis ne manque'}
                     mode={lotOffert && <ChoixMode parLot={false} basculer={poserParLot} />} />
        <Parcours gauche={<SectionsAGauche etiquette="Étapes de la saisie" avancement courante={courante} mener={mosaique.mener}
                                           sections={etapes.map((e, k) => ({ titre: e.titre, famille: familles[k]!, faite: etats[k]!.faite, dit: etats[k]!.dit, enErreur: enErreur(e.titre, rouges.erreurs) }))} />}>
            {recap !== null && <Recapitulatif recap={recap} nouvelle={() => poserRecap(null)} />}
            {recap === null && <ChoixDUnAutreDossier etapes={etapes} choix={choix} lire={(k) => saisies[k] ?? ''} changer={(v) => { for (const [k, x] of Object.entries(v)) changer(k, x) }} />}
            {recap === null && (
              <CadreDefilant mosaique={mosaique} auCurseur={prochain.suivreCurseur}>
              <Sections sections={etapes} saisies={saisies} erreurs={rouges.erreurs} changer={changerEtCocher}
                        mosaique={{ active: courante, teintes: familles.map((f) => f.teinte), larges: blocsLarges(etapes.map(tailleDeSection)), entrer: mosaique.entrer,
                                    apres: (s) => analyseDca && s.titre === Dca.etapePieces
                                      && <PanneauAnalyseDca dossier={analyseDca.dossier} cloture={analyseDca.cloture} reclamer={reclamerAvec} /> }}
                        avant={(s) => <InscritsDuDossier etape={s} etapes={etapes} choix={choix} lire={(k) => saisies[k] ?? ''}
                                                         changer={(v) => { for (const [k, x] of Object.entries(v)) changer(k, x) }}
                                                         aller={(titre) => mosaique.mener(etapes.findIndex((e) => e.titre === titre))} />} />
              </CadreDefilant>
            )}
            <Annonce texte={annonce} />
            <PiedListe>
              {recap === null && demandeRecue !== '' &&
                <button type="button" className="rig-lm-outil" onClick={() => lireDocument(demandeRecue)}>Lire le document</button>}
              {recap === null && prochain.libelle &&
                <button type="button" className="rig-lm-outil rig-eg-prochain" onClick={prochain.aller}>Prochain champ : <b>{prochain.libelle}</b> →</button>}
              <span className="rig-eg-espace" />
              {/* Le recapitulatif est en lecture seule : rien a verifier ni a creer avant « Nouvelle saisie ». */}
              <button type="button" className="rig-lm-outil" onClick={verifier} disabled={recap !== null}
                      title="Joue les contrôles de RIG v2 sur la saisie, sans rien créer">Vérifier</button>
              {rapide !== '' && recap === null &&
                <button type="button" className="rig-lm-outil" onClick={validerRapide} accessKey="l"
                        title="Valider la régularisation (Alt+L) : date de réception du jour, éléments réclamés cochés reçus, sans tableau de facturation">Validation rapide</button>}
              <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={creer} disabled={recap !== null}
                      title={`Dans RIG v2 : « ${d.valider} »`}>Créer</button>
            </PiedListe>
        </Parcours>
      </ListeModerne>

      <ListeModerne etiquette={`Saisies du greffe — ${d.titre}`}>
        <EnteteListe titre="Saisies du greffe" synthese={<><b>{lignes.length}</b> {auSingulier(d.sujet, lignes.length)}</>} />
        {vue && <Provenance vue={vue} />}
        {/* Une ligne de la base rouvre le tableau des editions de sa demande, en lecture seule (lot 5 du plan-0b5d53ce) ; le
            recapitulatif le montre a la place de la saisie, jusqu'a « Nouvelle saisie ». */}
        <TableLignes d={d} vue={vue} lignes={lignes} total={lignes.length}
                     ouvrir={(l) => {
                       if (!l.id || vue === null || vue.mode === 'exemple' || vue.exemples.includes(l.groupe)) return
                       if (l.rapide && l.saisies) { reprendre(l.saisies, l.rapide); return }
                       if ((l.etat === 'AFaire' || l.etat === 'EnCours') && l.saisies && Object.keys(l.saisies).length > 0) { reprendre(l.saisies); return }
                       void appeler<EditionGesteVue[]>('EcranGenere.EditionsDemande', l.id)
                         .then((editions) => ouvrirFiche(`${l.nom} — ${l.precisions}`, editions ?? []))
                     }} />
      </ListeModerne>
    </div>{lot}</ChoixDuDossier.Provider>
  )
}

/** La valeur d'une saisie telle que le recapitulatif la montre : une liste editable (un tableau JSON d'objets, ListeEditable.tsx -- le
 *  tableau des editions du DCA, lot 47 du plan-0b5d53ce) une ligne par objet, ses colonnes visibles (leurs titres, avec une majuscule ;
 *  les cles techniques « id », « code », « propose » sont en minuscules) jointes par « · » ; toute autre valeur telle quelle. */
function valeurLisible(valeur: string) {
  if (!valeur.trimStart().startsWith('[')) return valeur
  const lignes = lireLignes(valeur)
  if (lignes.length === 0) return valeur
  return (
    <ul className="rig-eg-recap__lignes">
      {lignes.map((l, i) => (
        <li key={i}>{Object.entries(l).filter(([k]) => k.charAt(0) !== k.charAt(0).toLowerCase()).map(([, v]) => v).join(' · ')}</li>
      ))}
    </ul>
  )
}

/** Le recapitulatif d'une saisie creee, en lecture seule (RIG v2 la montre ainsi apres la validation) : ce qui a ete saisi, etape par
 *  etape, le message de l'ecrivain et le tableau des editions mises dans la file (document, destinataire, file, etat). */
function Recapitulatif({ recap, nouvelle }: { recap: { saisies: Saisies; message: string; editions: EditionGesteVue[] }; nouvelle: () => void }) {
  const saisies = Object.entries(recap.saisies)
  return (
    <section className="rig-eg-recap" aria-label="Récapitulatif de la saisie enregistrée">
      <Intitule className="rig-kicker">Enregistré — récapitulatif (lecture seule)</Intitule>
      <p className="rig-eg-recap__message">{recap.message}</p>
      <dl className="rig-eg-recap__saisies">
        {saisies.map(([cle, valeur]) => (
          <div key={cle} className="rig-eg-recap__saisie"><dt>{cle}</dt><dd>{valeurLisible(valeur)}</dd></div>
        ))}
      </dl>
      {/* Le tableau des editions et le document produit (TableauEditionsGeste.tsx, partage avec la File). */}
      <TableauEditionsGeste editions={recap.editions} />
      <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={nouvelle}>Nouvelle saisie</button>
    </section>
  )
}

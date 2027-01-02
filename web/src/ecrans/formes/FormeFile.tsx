// FORME « FILE » : une file de travail (relances, injonctions, rejets, retours, files d'edition et d'impression,
// surveillances). Les tuiles chiffrees FILTRENT par etat, chaque ligne a sa case, les gestes de la fiche RIG v2 (Relancer,
// Imprimer, Transmettre, Signer...) s'appliquent EN LOT a la selection. Pas d'etapes : une file ne se « franchit » pas.
// Socle : composants/ListeModerne.tsx.
// LA RECHERCHE (lot 8 du plan « RIG v3 100 % fonctionnel », 26/11/2026) : celle des autres formes (useRecherche, commun.tsx) --
// quand un lecteur de la file sait chercher, le texte part dans la base, et ses lignes cherchees ne sont pas refiltrees ici.
// Mesure sur le bureau cache : une relance faite sortait des 200 lignes lues (les dossiers encore a relancer passent devant),
// et le champ de recherche, qui ne filtrait que ces 200 lignes, ne la retrouvait pas pour la relire.
// LES SAISIES DU GESTE (lot 8, 26/11/2026) : les Parametres des procedures de la file, quand elles en ont -- le cabinet et la
// decision d'une injonction (etape obligatoire « Cabinet et decision » de PROC_ISURV) -- se saisissent a cote de la liste, comme
// l'audience d'une Audience, et partent avec chaque geste en lot (par leur libelle). Une file sans parametre n'en montre aucun.
// LA CONFIRMATION (lot 6 du plan « Copie de dev de RIG v3 enrichie ») : un geste que RIG v2 fait confirmer porte sa question dans le
// descripteur (confirmations) -- « Annuler » des travaux d'impression, « Vider » une file PaperCut. Il ne part qu'apres « Oui », a la
// place des actions ; « Non » n'envoie rien. La question cite une saisie de l'action ({Autre imprimante}) ou les lignes visees
// ({lignes}) ; une saisie citee vide, la question ne se pose pas : le geste part, l'ecrivain le refuse avec le message de RIG v2.
// LES LIGNES EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026) : une ligne LUE avec son erreur (LigneLue.Erreur : « Pas de juge » d'une
// decision a signer) est rouge, son message dessous, et ne se coche pas -- aucun geste ne la vise ; un geste refuse met en rouge chaque
// ligne cochee que l'ecrivain refuse (ResultatGesteVue.erreurs, par id) et l'agent est amene a la premiere. Les saisies de l'action se
// controlent avant l'envoi (controlerChamps : exige vide, format faux), en rouge sous le champ.
// LES CRITERES (5e passage du lot 10 du plan-0b5d53ce, 03/12/2026) : la file montre les criteres du descripteur que SA BASE applique
// (vue.criteresCherches, IRechercheEcran.Criteres rendu par le serveur) et les envoie a la recherche (EcranGenere.Chercher) ; la base
// les applique, l'ecran ne les refiltre pas. fix-ok: mesure par le controle final du lot 10 -- la file n'envoyait aucun critere
// (SANS_CRITERE) : « N° rôle d'une ordonnance à rééditer » (PROC_ORDOSIGN) et « Juge », « Greffier », « État de signature »
// (PROC_SIGNJUD) ne se saisissaient pas. Un critere declare que la base n'applique pas n'est pas montre : ce serait un champ sans effet.
// Criteres et saisies de l'action partagent UN panneau : la liste moderne ne replie que le premier aside.rig-criteres (ListeModerne.tsx).
// LA TUILE « À CORRIGER » (lot 19 du plan-0b5d53ce, 04/12/2026) : les lignes en rouge -- lues en erreur (« Pas de juge »), ou refusees
// par un geste -- sont ce que l'agent doit corriger : la tuile « À corriger » les compte et les filtre. Une file dont un etat porte deja ce
// libelle (Signature electronique : A_CORRIGER, le juge demande une correction) n'a qu'UNE tuile, qui compte et montre les deux ; sinon la
// tuile s'ajoute en tete, tant qu'il reste une ligne rouge. fix-ok: mesure sur le bureau cache le 04/12/2026 (PROC_SIGNJUD, copie de dev
// 3801) -- l'en-tete disait « À corriger : 51 » et la tuile « À corriger » « 0 sur 67 » : elle ne comptait que l'etat A_CORRIGER.
// LES SAISIES DE LA LIGNE (saisiesDeLigne, lot 36 du plan-9ec7f16d) : la date de decision et LRAR d'une ordonnance se saisissent sur SA ligne, une fois
// cochee, comme dans la grille de RIG v2 (OPE_LISTE_ORDONNANCES.cs:1671-1688) ; decochee, elle retrouve sa valeur de depart (:1713-1722).
// LE PROGRAMME ROUVERT (plan-faba250a, lot 3, 22/12/2026) : les lignes cochees (useCocheesVisibles, par leur identifiant), les saisies de l'action,
// l'action qui attendait son « Oui », la recherche, les criteres et la tuile reviennent. Un geste sur deux groupes dont un seul est ecrit ne garde
// cochees que les lignes de l'autre.

import { useMemo, useState } from 'react'
import { useBrouillon, useRepere } from '../../brouillons'
import { aujourdhui } from '../../format'
import {
  BarreSelection, CartesChiffrees, EnteteListe, ListeModerne, PiedListe, normaliser, rouvrirCriteres, type ActionLigne, type CarteChiffree,
  type Teinte,
} from '../../composants/ListeModerne'
import type { ChampEcranVue, DescripteurEcranVue } from '../../plan/types'
import {
  SAISIES_QUI_RESTENT,
  Annonce, ChampSaisie, NoteRecherche, PanneauCriteres, Provenance, TableLignes, aCorriger, cleLigne, controlerChamps, enExemple,
  erreursDeChamps, erreursDeLignes, etatDe, auSingulier, gesteVaut, gestesDe, gestesParGroupe, refus, synthese, teinteEtat, useAnnonce, useErreurs, useGesteEnLot,
  useLignes, useRienPourLeDossier, useTexteDeDepart,
  type EditionGesteVue, type LigneTenue, type ResultatsParGroupe, type Saisies,
  actionsCopieLignes, clesDesLignes, partAuServeur, sansFichiersParmi, useSaisiesAVue, useCocheesVisibles, useOuvrirDossier,
} from './commun'
import { ChoixDeLAction, apresLeChoix, avecChoixParDefaut } from './ChoixDeLAction'
import { useRechercheEtFacettes } from './facettes'
import { TableauEditionsGeste } from './TableauEditionsGeste'
import { PreuveLrar, titresLrar, type PieceLrar } from './PreuveLrar'
import { Intitule } from '../../composants/Vignette'

/** Le libelle de la tuile des lignes en rouge, et la cle de son filtre quand aucun etat ne le porte. */
export const A_CORRIGER = 'À corriger'
const LIGNES_ROUGES = '\u0000rouges'

// Les gestes en lot vont a l'ecrivain de la procedure (type Agir, son nom), un envoi par procedure : ecrits, la file est
// relue et les cases decochees (plan « RIG v3 100 % fonctionnel », lot 2) ; sinon « Demonstration ».
// ouvrirLigne : un ecran dont une ligne s'ouvre CHEZ LUI (un lot d'inscriptions, EcranInscriptionsMasse.tsx) ; absent, le clic ouvre le dossier que la ligne nomme.
export function FormeFile({ d, ouvrirLigne }: { d: DescripteurEcranVue; ouvrirLigne?: ((l: LigneTenue) => void) | undefined }) {
  const lues = useLignes(d)
  const { vue, relire } = lues
  // LA LIGNE REFUSEE QUE LA RELECTURE NE REND PLUS (lot 18 du plan-0b5d53ce, 05/12/2026) : elle reste en rouge, avec son message, jusqu'au
  // geste suivant -- une autre session l'a relancee ou ecrite entre-temps. fix-ok: cause mesuree a l'ecran (copie de dev 3801, PROC_DBE_RELANCE,
  // 05/12/2026) : le bandeau disait « 1 ligne refusee en rouge », aucune ligne n'etait rouge, la relecture ne rendait que les lignes a relancer.
  const [refusees, poserRefusees] = useState<LigneTenue[]>([])
  const lignes = [...refusees.filter((r) => !lues.lignes.some((l) => cleLigne(l) === cleLigne(r))), ...lues.lignes]
  const [texte, poserTexte] = useRepere('recherche', useTexteDeDepart())
  const [etatChoisi, poserEtatChoisi] = useRepere<string | null>('tuile', null)
  const [annonce, annoncer] = useAnnonce()
  // Un clic sur une ligne ouvre le dossier qu'elle nomme (conv-3050) ; une ligne qui n'en nomme aucun deplie son detail.
  const dossier = useOuvrirDossier(vue, annoncer)
  const [piece, consulter] = useState<PieceLrar>()
  const [tenues, poserSaisies] = useBrouillon<Saisies>('saisies de l’action', {}, { ...SAISIES_QUI_RESTENT, jamaisGarde: sansFichiersParmi(d.parametres) })
  // Un choix montre pres de l'action (choixDeLAction) a une case cochee au depart ; il ne vit pas dans « Filtres », rien a y rouvrir.
  const choix = d.choixDeLAction ?? null
  const saisies = useMemo(() => avecChoixParDefaut(choix, d.parametres, tenues), [choix, d.parametres, tenues])
  useSaisiesAVue(choix ? {} : tenues)
  // Ce que l'agent a change sur les lignes, par « Libelle › id » ; la derniere date saisie sert aux lignes sans date de depart, le jour sinon.
  const [parLigne, poserParLigne] = useBrouillon<Saisies>('saisies des lignes', {}, SAISIES_QUI_RESTENT)
  const [derniereDate, poserDerniereDate] = useState(aujourdhui)
  const [criteres, poserCriteres] = useRepere<Saisies>('critères', {})
  // L'action qui attend « Oui », et les lignes qu'elle vise, par leur cle : sa question se pose sur celles qui sont encore la.
  const [attente, poserAttente] = useRepere<{ geste: string; visees: string[] } | null>('action à confirmer', null)
  // En rouge : les saisies de l'action (par libelle) et les lignes refusees par un geste (par cleLigne).
  const rouges = useErreurs()

  // Les tuiles comptent le travail REEL du greffe : un groupe encore en exemple (mode mixte) n'y entre pas.
  const comptees = lignes.filter((l) => !enExemple(vue, l))
  // Les criteres que la base applique ; la base les cherche, l'ecran ne les relit pas dans les lignes (criteresALEcran faux).
  // Un critere qui est aussi une saisie de l'action (parametresCherchent) n'a qu'UN champ, le sien : montre deux fois, l'un ecrasait l'autre.
  const cherches = d.criteres.filter((c) => (vue?.criteresCherches?.includes(c) ?? false)
    && !(d.parametresCherchent && d.parametres.some((p) => p.libelle === c)))
  // Une file dont les saisies sont aussi des criteres de recherche (parametresCherchent : les relances, lot 5 du plan-0b5d53ce) les envoie
  // a la recherche dans la base avec ces criteres ; ils ne filtrent pas les lignes a l'ecran (dates, cases : le serveur les applique).
  // Un objet stable : la recherche part a chaque nouvel objet.
  const envoyes = useMemo(() => (d.parametresCherchent ? { ...criteres, ...saisies } : criteres), [d.parametresCherchent, criteres, saisies])
  const { visibles: trouvees, enBase, filtre, etablie, facettes } = useRechercheEtFacettes(d, { ...lues, lignes }, texte, envoyes, { criteresALEcran: false, etats: false, garde: 'filtres' })
  const rienPourLeDossier = useRienPourLeDossier(texte, poserTexte, etablie && etatChoisi === null)
  // Un ecran qui s'ouvre vide invite a chercher (d.invite) ; ses tuiles, toutes a zero, ne diraient rien.
  const invite = d.invite && vue !== null && vue.mode !== 'erreur' && lignes.length === 0 && !filtre ? d.invite : undefined
  const rien = rienPourLeDossier ?? invite ?? (d.contenuDuLot && vue && lignes.length === 0 ? 'Aucun lot reçu pour l’instant.' : undefined)
  // Une ligne en rouge : lue en erreur, ou refusee par le dernier geste (voir l'en-tete, « la tuile À corriger »).
  const rouge = (l: LigneTenue) => !!(rouges.erreurs[cleLigne(l)] ?? l.erreur)
  const etatACorriger = d.etats.find((e) => normaliser(e.libelle) === normaliser(A_CORRIGER))?.code ?? null
  const dansTuile = (code: string, l: LigneTenue) => (code === LIGNES_ROUGES ? rouge(l) : l.etat === code || (code === etatACorriger && rouge(l)))
  const visibles = trouvees.filter((l) => etatChoisi === null || dansTuile(etatChoisi, l))
  const tuile = (code: string, libelle: string, teinte: Teinte): CarteChiffree => {
    const nombre = comptees.filter((l) => dansTuile(code, l)).length
    return {
      cle: code, titre: libelle, valeur: nombre, complement: `sur ${comptees.length}`,
      teinte,
      actif: etatChoisi === code, choisir: () => poserEtatChoisi(etatChoisi === code ? null : code), colonne: 'État',
      indication: etatChoisi === code ? 'Retirer ce filtre' : `Ne montrer que « ${libelle} »`,
    }
  }
  const nbRouges = comptees.filter(rouge).length
  const cartes: CarteChiffree[] = [
    ...(nbRouges > 0 && etatACorriger === null ? [tuile(LIGNES_ROUGES, A_CORRIGER, 'rouge')] : []),
    ...d.etats.map((e) => tuile(e.code, e.libelle, e.code === etatACorriger && nbRouges > 0 ? 'rouge' : teinteEtat(e))),
  ]

  // Les gestes en lot et leurs saisies : ceux de la procedure de l'ecran.
  const champs = d.parametres
  const gestes = gestesDe(d)
  // Un geste vise une ligne dans un etat qu'il declare (gesteVaut : a faire et en cours par defaut). Une ligne se coche si
  // au moins un geste la vise : « Désactiver » une demande FNIG envoyee (lot 16). Une ligne lue en erreur, aucun (CanSignature).
  // Un geste qui declare ses groupes (groupesGestes) ne vise que leurs lignes : « Facturer les ordonnances » (lot 6 du plan-2e5c5f29).
  const vaut = (geste: string, l: LigneTenue) => !l.erreur && gestes.includes(geste) && gesteVaut(d, geste, l.etat, l.groupe)
  // Resserrees sur les lignes affichees (plan-d19f5870, lot 2) : un filtre ne laisse jamais une ligne masquee cochee.
  // « Tout cocher » s'en tient aux etats que l'ecran declare (etatsToutCocher) : un dossier « À vérifier » se coche a la main.
  const coches = useCocheesVisibles('lignes cochées', { vue, lignes }, visibles, etablie, {
    cochable: (l) => gestes.some((g) => vaut(g, l)), enTout: (l) => !d.etatsToutCocher?.length || d.etatsToutCocher.includes(l.etat),
  })
  const { choisies } = coches
  const deLigne = d.saisiesDeLigne ?? []
  const cleSaisie = (l: LigneTenue, c: ChampEcranVue) => `${c.libelle} › ${l.id ?? ''}`
  const valeurDeLigne = (l: LigneTenue, c: ChampEcranVue): string | null => {
    const depart = l.saisies?.[c.libelle]
    if (depart === undefined) return null
    if (!choisies.includes(l)) return depart
    return parLigne[cleSaisie(l, c)] ?? (depart === '' && c.type === 'Date' ? derniereDate : depart)
  }
  // Decochee, une ligne oublie ce qu'on y avait saisi.
  const oublier = (lignes: readonly LigneTenue[]) => {
    const cles = lignes.flatMap((l) => deLigne.map((c) => cleSaisie(l, c)))
    if (cles.some((c) => c in parLigne)) poserParLigne((avant) => Object.fromEntries(Object.entries(avant).filter(([c]) => !cles.includes(c))))
  }
  const cases = {
    ...coches,
    basculer: (i: number) => { oublier(choisies.filter((l) => l.i === i)); coches.basculer(i) },
    toutes: (cocher: boolean) => { if (!cocher) oublier(choisies); coches.toutes(cocher) },
    // Comme la grille de RIG v2 (OPE_LISTE_ORDONNANCES.cs:1699-1713) : les suivantes, dans l'ordre affiche, dont le champ part de la meme valeur ; une ligne sans valeur n'entraine rien.
    avecSuivantes: !d.cocherSuivantesDeMeme ? undefined : (i: number) => {
      const rang = visibles.findIndex((l) => l.i === i)
      const valeur = visibles[rang]?.saisies?.[d.cocherSuivantesDeMeme!] ?? ''
      const suite = valeur === '' ? [] : visibles.slice(rang + 1).filter((l) => coches.cochable(l) && l.saisies?.[d.cocherSuivantesDeMeme!] === valeur)
      if (suite.length > 0) coches.toutes(true, [...choisies, ...suite])
      coches.basculer(i)
    },
  }
  const saisiesLignes = deLigne.length === 0 ? undefined : {
    champs: deLigne, valeur: valeurDeLigne,
    changer: (l: LigneTenue, c: ChampEcranVue, v: string) => {
      if (c.type === 'Date' && v !== '') poserDerniereDate(v)
      poserParLigne((avant) => ({ ...avant, [cleSaisie(l, c)]: v }))
      rouges.retirer(cleLigne(l))
    },
  }
  const saisiesDes = (visees: readonly LigneTenue[]): Saisies => Object.fromEntries(visees.flatMap((l) => deLigne.flatMap((c) => {
    const v = valeurDeLigne(l, c)
    return v === null || v === '' ? [] : [[cleSaisie(l, c), v]]
  })))
  const portee = (geste: string) => choisies.filter((l) => vaut(geste, l))
  // Pourquoi une action de la barre de selection est grisee : les lignes cochees sont dans un etat, ou un groupe, qu'elle ne vise pas.
  const pourquoiGrise = (geste: string) => {
    const etats = d.etats.filter((e) => gesteVaut(d, geste, e.code)).map((e) => `« ${e.libelle} »`)
    const groupes = d.groupesGestes?.[geste]?.map((g) => `« ${g} »`)
    return `« ${geste} » ne s’applique pas aux lignes cochées : il ne vaut que pour les lignes ${etats.join(', ')}` +
      (groupes && groupes.length > 0 ? ` du groupe ${groupes.join(', ')}` : '')
  }
  // Le geste mis en avant dans la barre : le premier. Un ecran dont chaque geste vise ses groupes met en avant le premier qui vaut pour
  // les lignes cochees -- une seule « Ordonnance à facturer » cochee : « Facturer les ordonnances », pas « Générer les injonctions » que
  // l'ecrivain refuse sur elle (lot 6 du plan-2e5c5f29). Les autres ecrans gardent le premier geste.
  const enAvant = gestesParGroupe(d) ? Math.max(0, gestes.findIndex((g) => portee(g).length > 0)) : 0
  const enLot = useGesteEnLot(d, vue, annoncer)
  // Les editions que le dernier geste a mises dans la file (ResultatGeste.Editions : les avis d'admission d'« Intégrer les créances »),
  // montrees sous son message comme le recapitulatif d'une Saisie (lot 8 du plan-0b5d53ce, 04/12/2026) ; le geste suivant les remplace.
  // fix-ok: mesure par le controle final du lot 8 -- le serveur rendait les 7 avis et le bordereau (r12\integrer.out), la File n'en
  // montrait que le message (r12\c3.png) : elle ne lisait pas ResultatGesteVue.editions.
  const [editions, poserEditions] = useState<EditionGesteVue[]>([])
  const editionsDe = (resultats: ResultatsParGroupe) => poserEditions(resultats.flatMap((x) => x.resultat.editions ?? []))
  // L'ACTION EN COURS (conv-3052, 21/12/2026 : « ya pas de spinner alors qu'elle tourne ») : son libelle, jusqu'a la reponse du serveur --
  // la barre noire montre sa roue a la place des actions, et aucune action ne repart entre-temps (ni de la barre, ni du menu « … », ni
  // du pied). Une action sur des lignes d'exemple ne part pas au serveur (partAuServeur) : rien a attendre, pas de roue. fix-ok: cause lue -- jouer et ajouter envoyaient le geste sans rien retenir : rien a l'ecran pendant la generation des
  // courriers, et ses boutons restaient cliquables (un second envoi possible).
  const [enCours, poserEnCours] = useState<string | null>(null)
  // Refuse : chaque ligne et chaque saisie que l'ecrivain refuse passe en rouge ; ecrit, plus rien ne l'est.
  const jouer = (geste: string, visees: LigneTenue[]) => {
    const envoyees = { ...saisies, ...saisiesDes(visees) }
    if (partAuServeur(d, vue, 'Agir', geste, visees, envoyees)) poserEnCours(geste)
    void enLot('Agir', geste, visees, envoyees,
      (n) => refus(geste, `sur ${n} ligne${n > 1 ? 's' : ''} : aucune n’est modifiée dans la base`),
      relire, coches.suivi)
      .then((resultats) => {
        editionsDe(resultats)
        const parLigne = erreursDeLignes(resultats)
        const parChamp = Object.assign({}, ...resultats.map((x) => erreursDeChamps(x.resultat)))
        rouges.poser(Object.assign({}, parLigne, parChamp))
        // Les saisies de l'action vivent dans le panneau « Filtres », replie pour la session : un champ rouge l'ouvre (une ligne rouge, non).
        if (Object.keys(parChamp).length > 0 && !choix) rouvrirCriteres()
        // Les lignes cochees que l'ecrivain refuse : gardees a l'ecran, rouges, si la relecture ne les rend plus. Hors de la liste, elle n'est
        // plus « a relancer » : son etat est vide (aucune tuile d'etat ne la compte, elle ne se coche pas), son message est sa ligne rouge.
        poserRefusees(visees.filter((l) => parLigne[cleLigne(l)] !== undefined)
          .map((l, k) => ({ ...l, i: -(k + 1), etat: '', erreur: parLigne[cleLigne(l)] ?? null })))
      })
      .finally(() => poserEnCours(null))
  }
  // La question de RIG v2 avant le geste, remplie ; null : aucune (le geste part aussitot), ou une saisie citee est vide.
  const questionDe = (geste: string, visees: LigneTenue[]): string | null => {
    const modele = d.confirmations?.[geste]
    if (modele === undefined) return null
    let vide = false
    const texte = modele.replace(/\{([^}]+)\}/g, (_, cle: string) => {
      const valeur = cle === 'lignes' ? visees.map((l) => l.nom).join(', ') : (saisies[cle] ?? '').trim()
      if (valeur === '') vide = true
      return valeur
    })
    return vide ? null : texte.trim()
  }
  const demander = (geste: string, visees: LigneTenue[]) => {
    if (enCours !== null) return
    // Les saisies de l'action d'abord : une fautive en rouge, rien ne part (ni question, ni geste).
    const fautives = controlerChamps(champs, saisies)
    rouges.poser(fautives)
    if (Object.keys(fautives).length > 0) { annoncer({ refus: aCorriger(Object.keys(fautives).length) }); return }
    const question = questionDe(geste, visees)
    if (question === null) jouer(geste, visees)
    else poserAttente({ geste, visees: visees.map(coches.cleDe) })
  }
  // Le geste qui AJOUTE a la file sans ligne cochee (d.gesteAjout : « Importer un nouveau fichier » de PROC_INTEGCREANCE), avec les
  // saisies de l'action ; ecrit, les saisies se vident et la file est relue. Lot 8 du plan-0b5d53ce (03/12/2026).
  const gesteAjout = d.gesteAjout ?? null
  const ajouter = (geste: string) => {
    if (enCours !== null) return
    const fautives = controlerChamps(champs, saisies)
    rouges.poser(fautives)
    if (Object.keys(fautives).length > 0) { annoncer({ refus: aCorriger(Object.keys(fautives).length) }); return }
    if (partAuServeur(d, vue, 'Ajouter', geste, [], saisies)) poserEnCours(geste)
    void enLot('Ajouter', geste, [], saisies, () => refus(geste, 'n’est pas envoyé : rien n’est ajouté dans la base'),
      () => { poserSaisies({}); relire() })
      .then((resultats) => {
        editionsDe(resultats)
        const parChamp = Object.assign({}, ...resultats.map((x) => erreursDeChamps(x.resultat)))
        rouges.poser(parChamp)
        if (Object.keys(parChamp).length > 0) rouvrirCriteres()
        poserRefusees([])
      })
      .finally(() => poserEnCours(null))
  }
  // La question se relit a chaque affichage : revenue apres fermeture, elle ne cite que les lignes encore la, et que ce geste vise encore.
  const aConfirmer = ((): { geste: string; visees: LigneTenue[]; question: string } | null => {
    if (attente === null) return null
    const cles = clesDesLignes(vue, lignes)
    const visees = lignes.filter((l) => attente.visees.includes(cles.get(l.i)!) && vaut(attente.geste, l))
    const question = visees.length > 0 ? questionDe(attente.geste, visees) : null
    return question === null ? null : { geste: attente.geste, visees, question }
  })()
  const confirmer = () => {
    if (aConfirmer === null) return
    poserAttente(null)
    jouer(aConfirmer.geste, aConfirmer.visees)
  }

  const effacer = () => { poserCriteres({}); poserSaisies({}); rouges.retirer(...champs.map((c) => c.libelle)) }
  const saisiesAction = champs.length > 0 && !choix && (
    <div className="rig-eg-saisies-action" data-saisies-action>
      <Intitule className="rig-kicker">Saisies de l’action</Intitule>
      {champs.map((c) => (
        <ChampSaisie key={c.libelle} champ={c} valeur={saisies[c.libelle] ?? ''} erreur={rouges.erreurs[c.libelle]}
                     changer={(v) => { poserSaisies((avant) => ({ ...avant, [c.libelle]: v })); rouges.retirer(c.libelle) }} />
      ))}
    </div>
  )

  if (piece) return <PreuveLrar piece={piece} retour={() => consulter(undefined)} />

  return (
    <div className="rig-proc__corps rig-eg" data-forme="File" ref={rouges.racine}>
      {cherches.length > 0 ? (
        <PanneauCriteres d={{ ...d, criteres: cherches }} criteres={criteres} effacer={effacer}
                         changer={(c, v) => poserCriteres((avant) => ({ ...avant, [c]: v }))}>
          {saisiesAction}
        </PanneauCriteres>
      ) : saisiesAction && (
        <aside className="rig-criteres rig-panneau" aria-label={`Saisies de l’action — ${d.titre}`}>
          {saisiesAction}
          <div className="rig-criteres__actions">
            <button type="button" className="rig-bouton rig-bouton--plat" onClick={effacer}>Effacer</button>
          </div>
        </aside>
      )}
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre}
                     synthese={synthese(d, vue, lignes, { erreurs: rouges.erreurs, montrees: filtre || etatChoisi !== null ? visibles.length : undefined })}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche }} facettes={facettes} />
        {vue && <Provenance vue={vue} />}
        <NoteRecherche enBase={enBase} />
        {!invite && <CartesChiffrees cartes={cartes} />}

        <Annonce texte={annonce} />
        {coches.reprise}
        <TableauEditionsGeste editions={editions} />

        <TableLignes d={d} vue={vue} lignes={visibles} total={lignes.length} erreurs={rouges.erreurs} rien={rien}
                     ouvrir={ouvrirLigne ?? dossier?.ouvrir} ouvrable={ouvrirLigne ? undefined : dossier?.peut} occupee={ouvrirLigne ? undefined : dossier?.cherche}
                     cases={cases} saisies={saisiesLignes}
                     // La ligne dépliée montre SON contenu : ses colonnes et leurs valeurs, les précisions en entier (la
                     // rangée les coupe à la largeur de la colonne).
                     detail={(l) => (
                       <div className="rig-eg-regles">
                         {([
                           [auSingulier(d.sujet, 1), l.nom],
                           ...d.colonnes.map((c, k) => [c.libelle, l.valeurs?.[k] ?? '']),
                           ['Précisions', l.precisions],
                           ['Groupe', d.groupes.length > 1 ? l.groupe : ''],
                           ['État', etatDe(d, l)?.libelle ?? l.etat],
                         ] as [string, string][]).filter(([, valeur]) => valeur !== '').map(([libelle, valeur], k) => (
                           <div key={k} className="rig-lm-champ">
                             <span className="rig-lm-champ__libelle">{libelle.charAt(0).toUpperCase() + libelle.slice(1)}</span>
                             <div className="rig-lm-champ__valeur">{valeur}</div>
                           </div>
                         ))}
                       </div>
                     )}
                     actions={(l) => {
                       const actions: ActionLigne[] = [
                         ...(ouvrirLigne ? [{ libelle: 'Ouvrir', agir: () => ouvrirLigne(l) }] : dossier?.peut(l) ? [{ libelle: 'Ouvrir le dossier', agir: () => dossier.ouvrir(l) }] : []),
                         ...gestes.map((g) => ({ libelle: g, desactive: !vaut(g, l) || enCours !== null, agir: () => demander(g, [l]) })),
                       ]
                       const id = l.id
                       if (id && !enExemple(vue, l)) for (const nature of l.piecesLrar ?? []) {
                         actions.push({ libelle: titresLrar[nature], agir: () => consulter({ id, nature }) })
                       }
                       return actions
                     }} />
        {choix && <ChoixDeLAction choix={choix} champs={champs} saisies={saisies} erreurs={rouges.erreurs}
                                  changer={(c, v) => { poserSaisies((avant) => apresLeChoix(choix, champs, avant, c, v)); rouges.retirer(c, choix.parDefaut) }} />}
        {/* Les gestes en lot, dans la barre noire de selection sous la liste (decision du 09/12/2026 avec le chef du plan-0b5d53ce,
            conv-2427 : elle remplace la barre d'actions en haut) : sur les lignes cochees -- une ligne qu'aucun geste ne vise ne se coche
            pas. La question d'un geste que RIG v2 fait confirmer y prend leur place jusqu'a la reponse, meme posee par le menu d'une ligne. */}
        <BarreSelection nombre={choisies.length} vider={() => { oublier(choisies); coches.vider() }} enCours={enCours}
                        question={aConfirmer && { geste: aConfirmer.geste, texte: aConfirmer.question, oui: confirmer, non: () => poserAttente(null) }}
                        actions={[...gestes.map((g, k): ActionLigne => {
                          const visees = portee(g)
                          return { libelle: g, fort: k === enAvant, desactive: visees.length === 0, agir: () => demander(g, visees),
                                   titre: visees.length === 0 ? pourquoiGrise(g) : undefined }
                        }), ...actionsCopieLignes(d, () => choisies)]} />
        <PiedListe aide={ouvrirLigne ? 'Un clic ouvre la ligne ; cochez des lignes, puis choisissez l’action.' : dossier ? 'Un clic ouvre le dossier ; cochez des lignes, puis choisissez l’action.' : 'Cochez des lignes, puis choisissez l’action.'}>
          {/* Le geste qui ajoute a la file ne vise aucune ligne cochee : il reste au pied, sans selection. */}
          {gesteAjout && <button type="button" className="rig-lm-outil" disabled={enCours !== null} onClick={() => ajouter(gesteAjout)}>{gesteAjout}</button>}
          <span><b>{visibles.length}</b> affichée{visibles.length > 1 ? 's' : ''}</span>
          <span>Cochées <b>{choisies.length}</b></span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

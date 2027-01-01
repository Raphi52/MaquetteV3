// FORME « OPERATION » : un geste ponctuel sur un ou quelques objets (supprimer ou liberer une instance, joindre,
// rapprocher ou remplacer un acteur, changer le juge-commissaire). Trois temps, et pas un de plus : CHOISIR les objets,
// voir les CONSEQUENCES (les regles de la fiche RIG v2 et ses champs), CONFIRMER par le bouton de la fiche. Ecran
// reuni : on agit dans UNE procedure a la fois (cocher une ligne d'une autre procedure repart d'elle).
// Une operation sur UN objet, designe par son numero (descripteur.objetUnique : PROC_XEX et son dossier RCS) n'a pas de
// liste : voir OperationSurUnObjet.
// Confirmer va a l'ecrivain de la procedure (type Confirmer, les objets choisis, les champs remplis) ; fait, la liste est
// relue (plan « RIG v3 100 % fonctionnel », lot 2). Sans ecrivain, la confirmation ne change rien et le dit.
// PLUSIEURS GESTES (lot 11) : une fiche RIG v2 qui offre plusieurs boutons sur les memes objets (« Générer » ou « Supprimer
// le bordereau » d'un envoi JAL, OPE_A_ENVOYER / OPE_DEJA_ENVOYER ; valider ou editer un certificat BODACC) les nomme dans
// descripteur.gestes : CONFIRMER montre un bouton par geste (gestesDe), chacun envoye a l'ecrivain sous son nom. Sans gestes
// nommes, le bouton valider seul, comme avant. fix-ok: mesure par le controle final du lot 11 (27/11/2026) -- confirmer
// n'envoyait que p.valider, si bien qu'un second geste V2 de la meme liste n'atteignait jamais son ecrivain.
// LA BASE (lot 2) : quand le lecteur sait chercher, le texte et les criteres cherchent dans la base (useRecherche) -- un
// objet sur UN numero aussi, qui n'est donc pas limite aux lignes deja lues ; un objet se deplie (ou s'ouvre, sur UN
// objet) sur SA fiche lue, en lecture (FicheLue, useFiche). fix-ok: mesure par le controle final du lot 2 (26/11/2026) --
// les deux operations filtraient seulement les lignes deja lues (passeCriteres/texteLigne a l'ecran, jamais chercher) et
// montraient leurs sections sans valeurs : aucun appel a EcranGenere.Chercher ni EcranGenere.Fiche ne partait.
// LES CHAMPS ROUGES (lot 16 du plan-0b5d53ce, 04/12/2026, mecanisme du lot 1) : un refus de l'ecrivain met en rouge le champ qu'il nomme
// (ResultatGesteVue.erreurs sans id : « Retour › Date de réception » d'un AR d'opposition) -- l'ecran revient aux CONSEQUENCES, ou le
// champ se corrige -- et chaque objet coche qu'il refuse (avec son id : un pli de surveillance), l'ecran revenant au CHOIX ; la
// synthese compte « À corriger : N ». Un champ corrige perd son rouge.
// L'OBJET AVANT DE CONFIRMER (descripteur.ficheAuxConsequences, plan-502d009e lot 5) : aux CONSEQUENCES, la fiche de l'objet coche, entiere, et ses champs
// modifiables deja remplis ; une valeur lue que l'agent vide part vide. Plusieurs objets : leurs noms, et les seuls champs a remplir.
// LE PROGRAMME ROUVERT (plan-faba250a, lot 3, 22/12/2026) : les objets choisis, les consequences, le temps et le mode « Par lot » reviennent. Des
// objets choisis, plus un seul n'est la : l'ecran revient au CHOIX et le dit ; les consequences saisies restent.

import { useEffect, useMemo, useRef, useState } from 'react'
import { useBrouillon, useRepere } from '../../brouillons'
import { BarreSelection, EnteteListe, ListeModerne, normaliser, PiedListe } from '../../composants/ListeModerne'
import type { DescripteurEcranVue } from '../../plan/types'
import {
  SAISIES,
  Annonce, BlocDeChamps, ChampSaisie, Exemple, FicheLue, NoteRecherche, PanneauCriteres, Provenance, SectionsEnBlocs, TableLignes, aCorriger, cleChamp,
  controlerSaisies, erreursDeChamps, erreursDeLignes, etatDe, figee, gestesDe, refus, useAnnonce, useErreurs, useFiche, useGeste, useLignes,
  champLu, sectionsDeLaFiche, useRecherche, useRienPourLeDossier, useTexteDeDepart, versLaBase, type DemandeGeste, type Saisies,
  actionsCopieLignes, sansFichiers, useCocheesVisibles,
} from './commun'
import { ApercuKbisLu } from './ApercuKbisLu'
import { useRechercheEtFacettes } from './facettes'
import { ObjetUniqueParLot } from './ObjetUniqueParLot'
import { ChoixMode, ModeParLot } from './SaisieParLot'
import { useColonnes } from './ResultatsEnColonnes'

const Temps = ['Choisir', 'Conséquences', 'Confirmer'] as const

export function FormeOperation({ d }: { d: DescripteurEcranVue }) {
  return d.objetUnique ? <OperationSurUnObjet d={d} /> : <OperationSurLaListe d={d} />
}

function OperationSurLaListe({ d }: { d: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const { vue, lignes, relire } = lues
  const [tempsGarde, poserTemps] = useRepere('temps', 0)
  const [texte, poserTexte] = useRepere('recherche', useTexteDeDepart())
  const [criteres, poserCriteres] = useRepere<Saisies>('critères', {})
  const [saisies, poserSaisies] = useBrouillon<Saisies>('conséquences', {}, { ...SAISIES, jamaisGarde: sansFichiers(d.sections) })
  const [annonce, annoncer] = useAnnonce()
  const jouer = useGeste(d, vue, annoncer)
  // En rouge : les champs des sections (par cle « Section › Libelle ») et les objets refuses (par cleLigne).
  const rouges = useErreurs()

  const { visibles, enBase, etablie, facettes } = useRechercheEtFacettes(d, lues, texte, criteres, { garde: 'filtres' })
  const rien = useRienPourLeDossier(texte, poserTexte, etablie)
  const { rangees, colonnes } = useColonnes(d, vue, visibles)
  // Resserrees sur les lignes affichees (plan-d19f5870, lot 2) : un filtre ne laisse jamais une ligne masquee cochee.
  const coches = useCocheesVisibles('objets choisis', lues, visibles, etablie)
  const { choisies } = coches
  // Un objet d'une autre procedure repart de lui.
  const basculer = (i: number) => {
    const ligne = lignes.find((l) => l.i === i)
    coches.basculer(i, ligne !== undefined && choisies[0] !== undefined && ligne.groupe !== choisies[0].groupe)
  }
  // Sans objet choisi, il n'y a rien a confirmer.
  const sansObjet = etablie && choisies.length === 0
  const temps = sansObjet ? 0 : tempsGarde
  useEffect(() => { if (sansObjet) poserTemps(0) }, [sansObjet, poserTemps])
  const gestes = gestesDe(d)
  const seul = d.ficheAuxConsequences && temps > 0 && choisies.length === 1 ? choisies[0] : undefined
  const { fiche } = useFiche(d, seul, vue)
  const lue = seul ? fiche?.fiche ?? null : null
  // La base dit que CET objet ne se traite pas (FicheEcran.LectureSeule, son motif) : l'agent le lit aux consequences, rien ne part.
  const empeche = !!lue?.lectureSeule
  // Un AUTRE objet : ce qui etait corrige sur le premier ne passe pas sur lui.
  const dernier = useRef<string | null | undefined>(undefined)
  useEffect(() => {
    if (!seul) return
    if (dernier.current !== undefined && dernier.current !== seul.id) poserSaisies({})
    dernier.current = seul.id
  }, [seul?.id, poserSaisies])
  const sections = !d.ficheAuxConsequences ? d.sections : lue ? sectionsDeLaFiche(d.sections, lue)
    : d.sections.map((s) => ({ ...s, champs: s.champs.filter((c) => c.type !== 'Tableau') })).filter((s) => s.champs.length > 0)
  const videe = (cle: string) => sections.some((s) => s.champs.some((c) => cleChamp(s.titre, c.libelle) === cle && !!champLu(lue, s.titre, c.libelle)?.valeur))
  // LES CONTROLES AVANT L'ENVOI (lot 1 du plan-0b5d53ce, repasse du lot 46) : chaque champ des sections (exige vide, format faux) et
  // chaque section obligatoire de la fiche RIG v2 sans aucun champ rempli passent en ROUGE, l'ecran revient aux CONSEQUENCES et l'agent
  // est amene au premier ; rien ne part. « Vérifier » (verifier vrai) controle les formats seuls, puis l'ecrivain joue ses controles sans
  // rien ecrire. fix-ok: cause lue le 10/12/2026 (repasse du lot 46) -- confirmer ne controlait que les sections obligatoires (manquantes),
  // sans aucun champ en rouge, et le disait en une phrase sous la liste qui finissait par « Démonstration : rien n'est enregistré » meme
  // sur un ecran branche a la base ; un champ exige vide ou une date fausse partait a l'ecrivain.
  const confirmer = (geste: string, verifier = false) => {
    const fautes = controlerSaisies(d.sections, saisies, !verifier)
    if (Object.keys(fautes).length > 0) {
      poserTemps(1)
      rouges.poser(fautes)
      annoncer({ refus: `${verifier ? 'Vérification : ' : ''}${aCorriger(Object.keys(fautes).length)}` })
      return
    }
    // Les criteres de la recherche partent aussi, sous leur libelle (comme les parametres d'une audience) : un geste RIG v2
    // qui porte sur toute la liste recherchee (les listes BODACC, OPE_LST_LISTE_REJ.cs:73-94) les lit ; les champs des
    // sections ont la cle « Section › Libelle », sans collision.
    const remplies = Object.fromEntries([...Object.entries(criteres), ...Object.entries(saisies)].filter(([cle, v]) => v.trim() !== '' || videe(cle)))
    const groupe = choisies[0]?.groupe ?? d.titre
    const demande: DemandeGeste = { type: 'Confirmer', nom: geste, groupe, ids: choisies.map((l) => l.id), valeurs: remplies, verifier }
    const part = !verifier && versLaBase(vue, demande)
    if (part) coches.suivi.partir(choisies)
    void jouer(demande,
      refus(verifier ? 'Vérifier' : geste, `sur ${choisies.length} objet${choisies.length > 1 ? 's' : ''} : rien n’est ${verifier ? 'vérifié' : 'modifié'} dans la base`),
      () => { coches.vider(); poserSaisies({}); poserTemps(0); relire() })
      .then((r) => {
        if (part) coches.suivi.revenir(choisies, false)   // ecrits, apres() les a deja decoches
        if (r === null || r.fait || r.controlesPasses) { rouges.poser({}); return }
        const champs = erreursDeChamps(r)
        const objets = erreursDeLignes([{ groupe, resultat: r }])
        // Le temps ou se corrige ce qui est en rouge : un champ aux consequences, un objet au choix.
        if (Object.keys(champs).length > 0) poserTemps(1)
        else if (Object.keys(objets).length > 0) poserTemps(0)
        rouges.poser({ ...champs, ...objets })
      })
  }
  // Une case que la fiche coche d'office se relit aussi avant de confirmer, laissée ou décochée : elle ne part pas tant que l'agent n'y touche pas, l'écrivain la tient alors pour cochée.
  const remplis = d.sections.flatMap((s) => s.champs.map((c) => {
    const saisie = saisies[cleChamp(s.titre, c.libelle)]
    return { c, v: c.type === 'Case' && champLu(lue, s.titre, c.libelle)?.valeur === 'oui' ? (saisie ?? 'oui') || 'Non' : saisie ?? '' }
  })).filter(({ v }) => v.trim() !== '')

  return (
    <div className="rig-proc__corps rig-eg" data-forme="Operation" ref={rouges.racine}>
      {temps === 0 && (
        <PanneauCriteres d={d} criteres={criteres} changer={(c, v) => poserCriteres((avant) => ({ ...avant, [c]: v }))}
                         effacer={() => poserCriteres({})} />
      )}
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre} facettes={temps === 0 ? facettes : undefined}
                     synthese={<><b>{choisies.length}</b> choisi{choisies.length > 1 ? 's' : ''}
                       {Object.keys(rouges.erreurs).length > 0 && <> · À corriger : {Object.keys(rouges.erreurs).length}</>}</>}
                     filtre={temps === 0 ? { valeur: texte, changer: poserTexte, indication: d.recherche } : undefined} />
        <ol className="rig-frise rig-frise--h rig-eg-temps" aria-label="Temps de l’opération">
          {Temps.map((t, k) => (
            <li key={t} className={`rig-frise__pas${k < temps ? ' rig-frise__pas--complet' : ''}${k === temps ? ' rig-frise__pas--courant' : ''}`}>
              <button type="button" className="rig-frise__bouton" aria-current={k === temps ? 'step' : undefined}
                      disabled={(k > 0 && choisies.length === 0) || (k > 1 && empeche)} onClick={() => poserTemps(k)}>
                <span className="rig-frise__pastille">{k < temps ? '✓' : k + 1}</span>
                <span className="rig-frise__libelle">{t}</span>
              </button>
            </li>
          ))}
        </ol>
        {temps === 0 && (
          <>
            {vue && <Provenance vue={vue} />}
            <NoteRecherche enBase={enBase} />
            <TableLignes d={d} vue={vue} lignes={rangees} total={lignes.length} erreurs={rouges.erreurs} rien={rien} colonnes={colonnes}
                         detail={(l) => <FicheLue d={d} l={l} vue={vue} />}
                         cases={{ ...coches, basculer,
                                  toutes: (cocher) => coches.toutes(cocher, visibles.filter((l) => !choisies[0] || l.groupe === choisies[0].groupe)) }} />
            {/* Les objets coches partent aux CONSEQUENCES par la barre noire de selection sous la liste (regle d'interface du 09/12/2026,
                conv-2427 : une action sur les lignes cochees n'est ni au pied ni en haut) ; elle n'est la qu'avec au moins un objet coche. */}
            <BarreSelection nombre={choisies.length} vider={coches.vider}
                            actions={[{ libelle: 'Suivant', fort: true, agir: () => poserTemps(1), titre: 'Voir ce que le geste change pour les lignes cochées' },
                                     ...actionsCopieLignes(d, () => choisies)]} />
          </>
        )}
        {temps === 1 && d.ficheAuxConsequences && (
          <div className="rig-eg-recap" aria-label="Objets de l’opération">
            <ul>{choisies.map((l) => <li key={l.i}><b>{l.nom}</b> — {l.precisions}</li>)}</ul>
          </div>
        )}
        {temps === 1 && seul && fiche && fiche.mode !== 'base' && fiche.message && <p className="rig-eg-note" role="note">{fiche.message}</p>}
        {temps > 0 && empeche && lue?.motif && <p className="rig-eg-note rig-eg-effet" role="note">{lue.motif}</p>}
        {temps === 1 && (
          <SectionsEnBlocs sections={sections} saisies={saisies} erreurs={rouges.erreurs} fiche={lue}
                    changer={(cle, v) => { poserSaisies((avant) => ({ ...avant, [cle]: v })); rouges.retirer(cle) }} />
        )}
        {temps === 2 && (
          <BlocDeChamps titre="Récapitulatif"><div className="rig-eg-recap">
            <p><b>{gestes.join(' ou ')}</b> sur :</p>
            <ul>{choisies.map((l) => <li key={l.i}><b>{l.nom}</b> — {l.precisions}</li>)}</ul>
            {remplis.length > 0 && (
              <dl className="rig-eg-lecture">
                {remplis.map(({ c, v }) => <div key={c.libelle} className="rig-eg-lecture__champ"><dt>{c.libelle}</dt><dd>{v === 'oui' ? 'Oui' : v}</dd></div>)}
              </dl>
            )}
          </div></BlocDeChamps>
        )}
        <Annonce texte={annonce} />
        {coches.reprise}
        <PiedListe aide={temps === 0 ? 'Cochez les lignes à traiter, puis « Suivant » dans la barre de sélection.' : undefined}>
          {temps > 0 && <button type="button" className="rig-lm-outil" onClick={() => poserTemps(temps - 1)}>Précédent</button>}
          {temps === 0 ? null : temps === 1 ? (
            <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={choisies.length === 0 || empeche}
                    onClick={() => poserTemps(temps + 1)}>Suivant</button>
          ) : (
            <>
              <button type="button" className="rig-lm-outil" disabled={choisies.length === 0 || empeche} onClick={() => confirmer(gestes[0]!, true)}
                      title={`Joue les contrôles de RIG v2 de « ${gestes[0]} », sans rien écrire`}>Vérifier</button>
              {gestes.map((g, k) => (
                <button key={g} type="button" className={`rig-lm-outil${k === 0 ? ' rig-lm-outil--fort' : ''}`} disabled={choisies.length === 0 || empeche} onClick={() => confirmer(g)}>{g}</button>
              ))}
            </>
          )}
        </PiedListe>
      </ListeModerne>
    </div>
  )
}

const TempsUnObjet = ['Lancement', 'Résultat'] as const

// Une operation sur UN objet designe par son numero, au lieu d'etre choisi dans une liste (PROC_XEX ; avant elle PROC_IA,
// retiree de la V3 le 03/12/2026, qui recevait sa liasse de la visionneuse des pieces, OPE_DOC_DEMAT.cs:818). Aucune
// liste : l'objet se designe par son numero, dans le seul critere du descripteur. Deux temps (proc_ia.md:151-156) :
// LANCEMENT -- l'objet, ce que le geste emporte (les sections), le bouton apres confirmation (OPE_IA.cs:66) --, puis
// RESULTAT (descripteur.resultat), qui n'existe qu'une fois le geste fait. Un objet deja traite s'ouvre sur son resultat
// et n'a plus de bouton : PROC_IA relit sa reponse sans rappeler le service (PROC_IA.cs:60-64) et cache le lancement des
// qu'une reponse existe (ETP_ENTETE.cs:36-37). Controle final du lot 1 (25/11/2026) : la liasse se cochait dans une liste,
// et le resultat et l'avis s'affichaient avant le lancement.
// PAR LOT (lot 12 du plan-0b5d53ce, 04/12/2026) : un descripteur qui ne l'exclut pas (d.parLot) offre « Un dossier | Par lot » ; par lot,
// ObjetUniqueParLot.tsx prend plusieurs numeros et joue la meme operation sur chacun, resultat ligne par ligne. fix-ok: ajout, cause lue
// le 04/12/2026 (controle du lot 12) -- OperationSurUnObjet ne prenait qu'un numero : PROC_XEX n'avait aucun mode par lot.
function OperationSurUnObjet({ d }: { d: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const { vue, lignes, relire } = lues
  const resultat = d.resultat ?? []
  const critere = d.criteres[0] ?? 'Numéro'
  const [numero, poserNumero] = useBrouillon('numéro', useTexteDeDepart(), { resteApresEcriture: true })
  const [tempsGarde, poserTemps] = useRepere('temps', 0)
  const [aConfirmer, poserAConfirmer] = useState(false)
  const [annonce, annoncer] = useAnnonce()
  const jouer = useGeste(d, vue, annoncer)
  const [parLot, poserParLot] = useRepere('par lot', false)
  const lotOffert = d.parLot !== false

  const trouver = (texte: string) => {
    const cherche = normaliser(texte.trim())
    return cherche === '' ? undefined : lignes.find((l) => normaliser(l.nom) === cherche)
  }
  // Le numero cherche aussi dans la base (son seul critere) : l'objet n'a pas a etre parmi les lignes deja lues.
  const parNumero = useMemo(() => ({ [critere]: numero }), [critere, numero])
  const { enBase, etablie } = useRecherche(lues, '', parNumero)
  const objet = trouver(numero)
  const temps = objet ? tempsGarde : 0
  const { fiche } = useFiche(d, objet, vue)
  const traite = objet !== undefined && figee(objet.etat)
  const etat = objet ? etatDe(d, objet) : undefined
  const tempsMontres = resultat.length > 0 ? TempsUnObjet : TempsUnObjet.slice(0, 1)
  // Un autre numero, un autre objet : deja traite, il s'ouvre sur son resultat.
  const saisir = (texte: string) => {
    const autre = trouver(texte)
    poserNumero(texte)
    poserTemps(autre && figee(autre.etat) && resultat.length > 0 ? 1 : 0)
    poserAConfirmer(false)
    annoncer(null)
  }
  // Un objet trouve PLUS TARD, par la recherche dans la base, s'ouvre comme s'il avait ete la a la frappe.
  const cleObjet = objet ? `${objet.groupe}\u0000${objet.nom}` : ''
  useEffect(() => {
    if (objet && figee(objet.etat) && resultat.length > 0) poserTemps(1)
    // objet : sa cle suffit (une relecture apres le geste ne doit pas changer de temps).
  }, [cleObjet])
  const lancer = () => {
    poserAConfirmer(false)
    if (objet) void jouer({ type: 'Confirmer', nom: d.valider, groupe: objet.groupe, ids: [objet.id], valeurs: {} },
      refus(d.valider, `sur « ${objet.nom} » : rien n’est modifié dans la base`), relire)
  }

  const lot = lotOffert && <ModeParLot ouvert={parLot}><ObjetUniqueParLot d={d} lues={lues} mode={<ChoixMode parLot basculer={poserParLot} />} /></ModeParLot>
  if (lotOffert && parLot) return <>{null}{lot}</>
  return (
    <><div className="rig-proc__corps rig-eg" data-forme="Operation">
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre} synthese={<>{critere} : <b>{objet?.nom ?? '—'}</b>{etat ? ` · ${etat.libelle}` : ''}</>}
                     mode={lotOffert && <ChoixMode parLot={false} basculer={poserParLot} />} />
        <ol className="rig-frise rig-frise--h rig-eg-temps" aria-label="Temps de l’opération">
          {tempsMontres.map((t, k) => (
            <li key={t} className={`rig-frise__pas${k < temps ? ' rig-frise__pas--complet' : ''}${k === temps ? ' rig-frise__pas--courant' : ''}`}>
              <button type="button" className="rig-frise__bouton" aria-current={k === temps ? 'step' : undefined}
                      disabled={k > 0 && !traite} onClick={() => poserTemps(k)}>
                <span className="rig-frise__pastille">{k < temps ? '✓' : k + 1}</span>
                <span className="rig-frise__libelle">{t}</span>
              </button>
            </li>
          ))}
        </ol>
        {temps === 0 && (
          <>
            <BlocDeChamps titre="Objet à retrouver">
              <div className="rig-bloc__champs">
                <ChampSaisie champ={{ libelle: critere, type: 'Texte', options: [] }} valeur={numero} changer={saisir} />
              </div>
            </BlocDeChamps>
            {vue && (
              <>
                <p className="rig-eg-note" role="note">
                  RIG v2 reçoit ce numéro de l’écran qui l’ouvre ; ici, il se saisit.
                  {vue.mode !== 'base' && lignes[0] && <> <Exemple /> par exemple « {lignes[0].nom} ».</>}
                </p>
                <Provenance vue={vue} />
                <NoteRecherche enBase={enBase} />
              </>
            )}
            {numero.trim() !== '' && !objet && (etablie || vue?.mode === 'erreur') && (
              <p className="rig-eg-annonce" role="status">Aucune ligne ne porte le numéro « {numero.trim()} ».</p>
            )}
            {objet && (
              <>
                <div className="rig-eg-recap" aria-label="Objet de l’opération">
                  <p><b>{objet.nom}</b> — {objet.precisions}</p>
                </div>
                {fiche && fiche.mode !== 'base' && fiche.message && <p className="rig-eg-note" role="note">{fiche.message}</p>}
                {/* La section que le descripteur nomme apercuKbis (PROC_XEX) se dessine en extrait Kbis, pas en champs (lot 13). */}
                <SectionsEnBlocs sections={d.sections.filter((s) => s.titre !== d.apercuKbis)} saisies={{}} changer={() => undefined} lecture
                          fiche={fiche?.fiche ?? null} />
                {d.apercuKbis && <ApercuKbisLu d={d} objet={objet} />}
                {traite ? (
                  <p className="rig-eg-note" role="note">
                    {etat?.libelle ?? 'Déjà traité'} : le résultat se relit sans relancer « {d.valider} ».
                  </p>
                ) : resultat.length > 0 && (
                  <p className="rig-eg-note" role="note">
                    Le résultat ({resultat.map((s) => s.titre).join(', ')}) s’affiche au temps suivant, une fois « {d.valider} » fait.
                  </p>
                )}
                {aConfirmer && (
                  <div className="rig-eg-recap" role="alertdialog" aria-label="Confirmation">
                    <p>{d.valider} sur « {objet.nom} » ?</p>
                    <div className="rig-eg-edition-actions">
                      <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={lancer}>Confirmer</button>
                      <button type="button" className="rig-lm-outil" onClick={() => poserAConfirmer(false)}>Annuler</button>
                    </div>
                  </div>
                )}
              </>
            )}
          </>
        )}
        {temps === 1 && objet && (
          <>
            <div className="rig-eg-recap" aria-label="Objet de l’opération">
              <p><b>{objet.nom}</b> — {objet.precisions}</p>
            </div>
            <SectionsEnBlocs sections={resultat} saisies={{}} changer={() => undefined} lecture fiche={fiche?.fiche ?? null} />
          </>
        )}
        <Annonce texte={annonce} />
        <PiedListe>
          {temps === 1 && <button type="button" className="rig-lm-outil" onClick={() => poserTemps(0)}>Précédent</button>}
          {temps === 0 && objet && !traite && (
            <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={aConfirmer}
                    onClick={() => { annoncer(null); poserAConfirmer(true) }}>{d.valider}</button>
          )}
          {temps === 0 && traite && resultat.length > 0 && (
            <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={() => poserTemps(1)}>Voir le résultat</button>
          )}
        </PiedListe>
      </ListeModerne>
    </div>{lot}</>
  )
}

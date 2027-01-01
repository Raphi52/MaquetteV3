// FORME « FICHE » : corriger un objet existant (une affaire, un dossier, une creance). On le RETROUVE (criteres et
// resultats), puis on le corrige dans un formulaire par sections aux vrais champs (texte, date, liste, case), et on
// Enregistre ou on revient aux resultats. Un champ laisse vide garde la valeur de la base : une section obligatoire ne manque donc
// jamais ici. La regle de la creation (Saisie, « au moins un champ rempli ») n'y vaut pas : appliquee a une fiche, elle
// redemandait l'objet deja ouvert (« Corriger une affaire » : « Instance est obligatoire », controle final du lot 1,
// 25/11/2026). Une ligne figee (verrouillee par un autre utilisateur...) s'ouvre en lecture seule.
//
// BRANCHEE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 2, 26/11/2026) : une ligne de la base ouvre SA fiche lue
// (useFiche) -- chaque champ porte sa valeur, seuls ceux que l'ecrivain sait enregistrer se saisissent ; un objet que RIG
// v2 tient verrouille s'ouvre en lecture seule avec le message de RIG v2. Enregistrer n'envoie que les champs CHANGES
// (useGeste) ; ecrit, la fiche et la liste sont relues dans la base ; refuse par un controle de RIG v2, son message, et
// la saisie reste a l'ecran. Une ligne d'exemple garde la demonstration.
// LES CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026) : Enregistrer controle d'abord (controlerSections : un champ exige vide, un
// format faux) et met chaque champ fautif en rouge, son message dessous, l'agent amene au premier -- rien ne part ; refuse par
// l'ecrivain, ses champs passent en rouge de meme (ResultatGesteVue.erreurs). « Vérifier » joue les memes controles, puis ceux de
// l'ecrivain, sans rien ecrire (EcranGenere.Verifier). Corriger un champ retire son rouge.
// LES GESTES NOMMES D'UNE FICHE (descripteur Gestes ; lot 7 du plan-0b5d53ce, 03/12/2026 : « Ajouter un bénéficiaire » et « Supprimer le
// bénéficiaire » de PROC_BE, les modes AddBe et ListBe de RIG v2) : un bouton par geste, envoye sous son nom sur l'objet ouvert avec ce
// que la fiche AFFICHE dans ses champs modifiables (la saisie, sinon la valeur lue ; non vide) ; l'ecrivain dit ce qu'il en fait. Fait :
// la fiche se ferme et la liste est relue (l'objet a pu disparaitre, ou un autre apparaitre) ; refuse : ses champs en rouge, la saisie
// reste. fix-ok: mesure sur le bureau cache (03/12/2026, capture c10 du lot 7) -- envoyer la seule saisie faisait refuser « Ajouter un
// bénéficiaire » sur des champs AFFICHES remplis (MORICE, 27/04/1940...) : l'ecrivain partait d'une identite vide, l'ecran montrait la lue.
// PAR LOT (lot 12 du plan-0b5d53ce, 04/12/2026) : une Fiche que son descripteur n'en exclut pas (d.parLot) offre « Un dossier | Par lot »
// au-dessus de sa liste ; par lot, FicheParLot.tsx coche plusieurs lignes et joue le MEME geste unitaire sur chacune. fix-ok: ajout,
// pas un correctif a l'aveugle -- lu le 04/12/2026 : le mode par lot du lot 2 ne valait que pour une Saisie (Pont/EcransGeneres/
// Descripteur.cs, ParLot : « Sans effet hors d'une Saisie ») ; une Fiche (PROC_MMA, PROC_MDIL) ne traitait qu'un objet a la fois.
// LE PASSEPORT ET LA MOSAÏQUE (plan-3f307c79, lot 2, 30/12/2026) : l'objet ouvert et ses sections numerotees a gauche ; a droite toutes ses
// sections en blocs teintes, chacune coupee en champs a saisir et valeurs a lire -- FicheSommaire.tsx et Sections (commun.tsx).
// UNE FICHE QUITTEE GARDE SA SAISIE (22/12/2026, conv-3074) : chaque objet a la sienne (useBrouillon, src/brouillons.tsx). « ← Résultats »
// ne l'efface plus : rouverte, la fiche la montre et le dit ; « Abandonner la saisie » remet les valeurs de la base.
// LE PROGRAMME ROUVERT (22/12/2026, conv-3081) : la fiche ouverte et sa section reviennent avec la saisie (useRepere). Seuls ses identifiants
// sont gardes : la fiche est RELUE, et ne s'y reposent que les champs changes -- ce qu'un collegue a corrige entre-temps ailleurs reste, un
// champ remis a sa valeur lue n'est plus une saisie ; LE MEME champ corrige par lui se signale, et rien ne part avant le choix de l'agent
// (entreTemps.tsx, lot 11). Absente de la liste de travail (trouvee par une recherche), elle est lue par sa route.

import { useContext, useEffect, useRef } from 'react'
import { useBrouillon, useBrouillonCommence, useRepere } from '../../brouillons'
import { PiedListe, PointEtat } from '../../composants/ListeModerne'
import type { DescripteurEcranVue } from '../../plan/types'
import { FicheParLot } from './FicheParLot'
import { FicheSommaire } from './FicheSommaire'
import { Resultats } from './Resultats'
import { ChoixMode, ModeParLot } from './SaisieParLot'
import { ChoixDuDossier, useChoixDuDossier } from './choixDuDossier'
import { AvisCroises, enErreurs, estCroise, useVus, type ChoixCroises } from './entreTemps'
import {
  DossierDeLEcran, SAISIES, Annonce, aCorriger, champLu, cleChamp, controlerSections, deLaBase, decideSansValider, enClair, erreursDeChamps, etatDe, figee, masque, memeValeur, refus, sansFichiers, teinteEtat, useAnnonce,
  useErreurs, useFiche, useFicheOuverte, useGeste, useLignes, type Erreurs, type FicheVue, type LigneTenue, type ResultatGesteVue, type Saisies,
} from './commun'

/** Le brouillon de la fiche d'une ligne : son groupe et son id -- deux registres peuvent porter le meme id ; sans id, son rang. */
const cleFiche = (l: LigneTenue) => `fiche ${l.groupe}\u0000${l.id ?? l.i}`

/** Un champ seulement VIDE est un changement aussi : il se garde comme les autres. */
const aChange = (s: Saisies) => Object.keys(s).length > 0

/** La ligne ouverte. Elle se retrouve par son objet apres une relecture, qui renumerote les lignes : son groupe et son id -- deux registres
 *  peuvent porter le meme id. Sans id (une ligne d'exemple), par son rang. */
interface Ouverte { groupe: string; id: string | null; i: number }

export function FormeFiche({ d }: { d: DescripteurEcranVue }) {
  const lignesLues = useLignes(d)
  const { vue, lignes, relire } = lignesLues
  const [ouverte, poserOuverte] = useRepere<Ouverte | null>('fiche ouverte', null)
  const [section, poserSection] = useRepere<{ fiche: string; titre: string } | null>('section de la fiche', null)
  const [annonce, annoncer] = useAnnonce()
  const jouer = useGeste(d, vue, annoncer)
  const rouges = useErreurs()
  const [parLot, poserParLot] = useRepere('par lot', false)
  // La fiche qu'un geste a fait ouvrir dans cet ecran (ResultatGeste.Ouvrir, lot 19 du plan-0b5d53ce), sinon la ligne choisie.
  const [ouverteParGeste, fermerOuverteParGeste] = useFicheOuverte()
  const sel = ouverteParGeste ?? (ouverte === null ? undefined
    : ouverte.id === null ? lignes.find((l) => l.i === ouverte.i)
      : lignes.find((l) => l.groupe === ouverte.groupe && l.id === ouverte.id)
        ?? (deLaBase(vue, ouverte) ? { nom: '', precisions: '', etat: '', faites: [], ...ouverte } : undefined))
  const { fiche: vueFiche, relire: relireFiche } = useFiche(d, sel, vue)
  const fiche = vueFiche?.fiche ?? null
  const cleSaisie = sel ? cleFiche(sel) : 'fiche'
  const [saisies, rangerSaisies] = useBrouillon<Saisies>(cleSaisie, {}, { ...SAISIES, commence: aChange, jamaisGarde: sansFichiers(d.sections) })
  const { vus, poser: poserSaisies, revoir } = useVus<Saisies>(cleSaisie, rangerSaisies, (cle) => {
    const [titre = '', libelle = ''] = cle.split(' › ')
    return champLu(fiche, titre, libelle)?.valeur
  })
  const commencee = useBrouillonCommence()
  // Les codes a leur libelle, comme dans une saisie (Champ.AvecCodes) : les memes listes pour toutes les fiches de l'ecran.
  const codes = useChoixDuDossier(d, '', '')

  // « ← Résultats » : la fiche unique du dossier d'ou l'ecran vient ne se rouvre pas d'elle-meme (Resultats.tsx).
  const dossier = useContext(DossierDeLEcran)
  const revenir = () => { if (dossier) dossier.arrive = true; fermerOuverteParGeste(); poserOuverte(null); rouges.poser({}) }
  const fermer = () => { revenir(); annoncer(null) }
  // Un enregistrement qui SUPPRIME l'objet (la case « Supprimer » d'un depot, d'un acte) : la fiche, lue avant lui, ne se relit plus. L'ecran revient a la
  // liste, le compte rendu du geste avec. fix-ok: cause lue (lot 10 du plan-30d57fd7, 31/12/2026) -- « Fiche figée () » et « Rien ne porte l'identifiant » restaient a l'ecran.
  const relueApresGeste = useRef(false)
  useEffect(() => {
    if (!vueFiche || !relueApresGeste.current) return
    relueApresGeste.current = false
    if (vueFiche.mode === 'exemple') revenir()
  }, [vueFiche])
  // Un geste nomme part avec ce que l'agent VOIT (la saisie, sinon la valeur lue) : un champ rouge « obligatoire » ne peut pas etre un
  // champ affiche rempli. Il part de la fiche ouverte, ou de l'apercu d'une ligne, sans rien saisir.
  const agir = (geste: string, l: LigneTenue, lueIci: FicheVue | null, saisiesIci: Saisies) => {
    const affiches = Object.fromEntries(d.sections.flatMap((s) => s.champs.map((c) => {
      const cle = cleChamp(s.titre, c.libelle)
      const lu = lueIci ? champLu(lueIci, s.titre, c.libelle) : undefined
      if (lueIci ? !lu?.modifiable : c.type === 'Tableau') return null
      const v = saisiesIci[cle] ?? lu?.valeur ?? ''
      return v.trim() !== '' ? [cle, v] as const : null
    }).filter((x): x is readonly [string, string] => x !== null)))
    void jouer({ type: 'Enregistrer', nom: geste, groupe: l.groupe, ids: [l.id], valeurs: affiches },
      refus(geste, `: « ${l.nom} » n’est pas modifiée dans la base`),
      // fix-ok: cause mesuree au bureau cache (30/12/2026, jugement definitif 2017J000012) -- fermer() effacait le compte rendu que useGeste venait
      // d'annoncer : la fiche se fermait sans dire ce qui etait ecrit. La liste le montre (Resultats, annonce).
      () => { poserSaisies(() => ({})); revenir(); relire() }).then((r) => rouges.poser(erreursDeChamps(r)))
  }

  // LA CONFIRMATION (lot 26 du plan-30d57fd7, 01/01/2027), comme la File et l'Etat : un geste que RIG v2 fait confirmer (« Voulez-vous vraiment supprimer ce rôle ? ») ne part
  // qu'apres « Oui ». Demande depuis la liste, il ouvre d'abord la fiche : la question se pose devant ce qui va disparaitre.
  const [attente, poserAttente] = useRepere<{ fiche: string; geste: string } | null>('action à confirmer', null)
  const ouvrir = (l: LigneTenue) => {
    poserOuverte({ groupe: l.groupe, id: l.id ?? null, i: l.i }); rouges.poser({})
    if (!commencee(cleFiche(l))) poserSection(null)
    annoncer(commencee(cleFiche(l)) ? 'Votre saisie est revenue, elle n’est pas encore enregistrée.' : null)
  }
  const aConfirmer = (geste: string) => d.confirmations?.[geste] !== undefined

  const lotOffert = d.parLot !== false
  const lot = lotOffert && <ModeParLot ouvert={parLot && !sel}><FicheParLot d={d} lues={lignesLues} mode={<ChoixMode parLot basculer={poserParLot} />} /></ModeParLot>
  if (!sel) {
    if (lotOffert && parLot) return <>{null}{lot}</>
    return <ChoixDuDossier.Provider value={codes}><Resultats d={d} lignes={lignesLues} forme="Fiche" invite="Choisissez une ligne pour voir sa fiche, double-cliquez pour la modifier."
                      mode={lotOffert ? <ChoixMode parLot={false} basculer={poserParLot} /> : undefined} annonce={annonce}
                      gestes={{
                        ouvrir: (l, lueIci) => ((lueIci ? lueIci.lectureSeule : figee(l.etat)) || d.colonnes.length > 0 ? 'Ouvrir la fiche' : 'Modifier'),
                        gestes: (l, lueIci) => ((lueIci ? lueIci.lectureSeule : figee(l.etat)) ? []
                          : d.gestes.filter((g) => lueIci?.gestesInactifs?.[g] === undefined).map((g) => ({ libelle: g, agir: () => { if (aConfirmer(g)) { ouvrir(l); poserAttente({ fiche: cleFiche(l), geste: g }) } else agir(g, l, lueIci, {}) } }))),
                      }}
                      ouvrir={(l) => { poserAttente(null); ouvrir(l) }} />{lot}</ChoixDuDossier.Provider>
  }

  // Une fiche relue hors de la liste n'a pas de ligne : la base dit son nom.
  const nom = (fiche?.precisions ? fiche.nom : sel.nom) || (fiche?.nom ?? '')
  const etat = etatDe(d, sel)
  // fix-ok: mesure sur le bureau cache (26/11/2026, instance 2026OP01662 de la base de dev) -- apres un Enregistrer, la
  // ligne relue passe « Modifiée » (Validee), que figee() fige : la fiche se rouvrait en lecture seule, alors que RIG v2
  // remodifie une instance autant de fois qu'il faut (une demande MJUD par fois). Fiche LUE : la base decide (verrou de
  // RIG v2 = LectureSeule) ; sans fiche (ligne d'exemple), l'etat de la ligne fige comme avant.
  const lecture = fiche ? fiche.lectureSeule : figee(sel.etat)
  // Les champs CHANGES : une saisie qui differe de la valeur lue (sans fiche lue : tout champ rempli).
  const changes = Object.fromEntries(d.sections.flatMap((s) => s.champs.map((c) => {
    const cle = cleChamp(s.titre, c.libelle)
    const v = saisies[cle]
    if (v === undefined) return null
    if (fiche) return champLu(fiche, s.titre, c.libelle)?.modifiable && !memeValeur(c)(v, champLu(fiche, s.titre, c.libelle)!.valeur) ? [cle, v] as const : null
    return v.trim() !== '' && c.type !== 'Tableau' ? [cle, v] as const : null
  }).filter((x): x is readonly [string, string] => x !== null)))
  // Les champs qu'un collegue a corriges aussi : l'agent choisit, champ par champ (dans la section, ou en tete si elle ne le montre pas).
  const choix: ChoixCroises = !fiche || lecture ? {} : Object.fromEntries(d.sections.flatMap((s) => s.champs.flatMap((c) => {
    const cle = cleChamp(s.titre, c.libelle)
    const base = champLu(fiche, s.titre, c.libelle)!
    if (!(cle in changes) || !estCroise(saisies[cle], vus[cle], base.valeur, memeValeur(c))) return []
    return [[cle, {
      libelle: c.libelle, base: enClair(c, base.valeur), cache: masque(s, c, saisies, fiche),
      garder: () => { revoir(cle, base.valeur); annoncer(null) },
      prendre: () => { poserSaisies(({ [cle]: _, ...autres }) => autres); annoncer(null) },
    }] as const]
  })))
  // Les controles avant l'envoi : un champ que l'ecrivain enregistre, exige et vide (sa valeur courante : saisie, sinon lue) ; un format
  // faux sur ce que l'agent a SAISI. Sans fiche lue (ligne d'exemple), les formats seuls : un champ vide y garde la valeur de la base.
  const controler = (): Erreurs => controlerSections(d.sections, (s, c) => {
    if (lecture) return null
    const saisie = saisies[cleChamp(s.titre, c.libelle)]
    if (!fiche) return saisie === undefined ? null : { valeur: saisie, saisie: true }
    const lu = champLu(fiche, s.titre, c.libelle)
    if (!lu?.modifiable) return null
    return { valeur: saisie ?? lu.valeur, saisie: saisie !== undefined && saisie !== lu.valeur }
  }, fiche !== null && !decideSansValider(saisies[cleChamp('Décision', 'Décision')] ?? ''))
  // Rien ne part tant qu'un champ est rouge : l'agent est amene au premier.
  const bloque = (prefixe = ''): boolean => {
    if (rouges.retenir(choix, annoncer, prefixe)) return true
    const e = controler()
    rouges.poser(e)
    const n = Object.keys(e).length
    if (n > 0) annoncer({ refus: `${prefixe}${aCorriger(n)}` })
    return n > 0
  }
  const enregistrer = () => {
    if (bloque()) return
    // Sans fiche lue, « change » = rempli : la meme regle que sectionFaite (la demonstration d'avant le lot 2).
    if (Object.keys(changes).length === 0) {
      annoncer(fiche
        ? `Aucun champ n’est modifié : « ${nom} » garde les valeurs de la base.`
        : refus('Enregistrer', `: aucun champ n’est modifié, « ${nom} » garde les valeurs de la base`))
      return
    }
    void jouer({ type: 'Enregistrer', groupe: sel.groupe, ids: [sel.id], valeurs: changes },
      refus('Enregistrer', `: « ${nom} » n’est pas modifiée dans la base, la fiche reste ouverte`),
      () => { relueApresGeste.current = fiche !== null; poserSaisies(() => ({})); relireFiche(); relire() }).then(montrer)
  }
  // « Vérifier » : les controles de l'ecran, puis ceux de l'ecrivain sur les champs changes ; rien n'est ecrit, la saisie reste.
  const verifier = () => {
    if (bloque('Vérification : ')) return
    void jouer({ type: 'Enregistrer', groupe: sel.groupe, ids: [sel.id], valeurs: changes, verifier: true },
      refus('Vérifier', `: « ${nom} » n’est pas vérifiée dans la base`)).then(montrer)
  }
  // Ce que l'ecrivain rend : ses champs en rouge, et ce qu'il PROPOSE (ResultatGeste.Propositions -- les articles d'une mention en marge,
  // EcrivainMentionsEnMarge) pose dans les champs modifiables restes vides, comme la Saisie ; le rouge reste, son message dit quoi verifier.
  // fix-ok: ajout mesure (lot 12 du plan-0b5d53ce, 04/12/2026) -- la Fiche ignorait les propositions (seule FormeSaisie les posait) : un
  // refus qui propose les articles a confirmer laissait le champ vide.
  const montrer = (r: ResultatGesteVue | null) => {
    rouges.poser(erreursDeChamps(r))
    const p = r?.propositions ?? {}
    const affiche = (cle: string) => {
      const [section = '', libelle = ''] = cle.split(' › ')
      const lu = fiche ? champLu(fiche, section, libelle) : undefined
      return fiche && !lu?.modifiable ? null : saisies[cle] ?? lu?.valeur ?? ''
    }
    const cles = Object.keys(p).filter((c) => affiche(c)?.trim() === '')
    if (cles.length > 0) poserSaisies((avant) => ({ ...avant, ...Object.fromEntries(cles.map((c) => [c, p[c]!])) }))
  }
  const changer = (cle: string, v: string) => {
    // Remis a sa valeur lue, le champ n'est plus une saisie : garde, il reviendrait effacer la correction d'un collegue.
    const [titre = '', libelle = ''] = cle.split(' › ')
    const c = d.sections.find((s) => s.titre === titre)?.champs.find((x) => x.libelle === libelle)
    const lu = champLu(fiche, titre, libelle)
    const inchange = c !== undefined && memeValeur(c)(lu?.valeur ?? '', v)
    // Le texte propose suit le choix (ChampFiche.ProposeSelon) tant que l'agent n'a rien ecrit de lui-meme.
    const code = v.split(' · ')[0]!.trim()
    const proposes = fiche?.sections.find((s) => s.titre === titre)?.champs.filter((x) => x.modifiable && x.proposeSelon === libelle) ?? []
    poserSaisies((avant) => {
      const apres = inchange ? Object.fromEntries(Object.entries(avant).filter(([c]) => c !== cle)) : { ...avant, [cle]: v }
      for (const x of proposes) {
        const sienne = cleChamp(titre, x.libelle)
        const actuel = avant[sienne] ?? x.valeur
        if (actuel.trim() === '' || Object.values(x.propositions ?? {}).includes(actuel)) apres[sienne] = x.propositions?.[code] ?? ''
      }
      return apres
    })
    rouges.retirer(cle, cle.split(' › ')[0]!)
  }
  // Le pied ne porte que ce qui sert, hors lecture seule : Enregistrer et Vérifier si un champ se saisit (fiche lue : un champ modifiable ;
  // sans fiche lue, les champs de la demonstration), les gestes nommes s'il y en a ; rien du tout sinon. Plus d'« Annuler » : il appelait
  // le meme fermer() que « ← Résultats » du passeport ; ni de phrase d'aide. fix-ok: lu le 11/12/2026 (conv-2480) -- une fiche
  // verrouillee, ou dont l'ecrivain n'enregistre aucun champ de CET objet (ChampFiche.Modifiable faux partout), gardait Enregistrer et
  // Vérifier, grises ou sans rien a envoyer.
  const enregistrable = !lecture && (!fiche || fiche.sections.some((s) => s.champs.some((c) => c.modifiable)))
  // Un bouton gris dit pourquoi, sous l'en-tete et au survol (comme FormeConsultation.tsx) ; une raison vide : le geste n'a pas de sens ici, il ne se montre pas.
  const inactifs = fiche?.gestesInactifs ?? {}
  const gestes = lecture ? [] : d.gestes.filter((g) => inactifs[g] !== '')
  const question = attente?.fiche === cleFiche(sel) && gestes.includes(attente.geste) && !inactifs[attente.geste] ? attente.geste : null
  const raisons = [...new Set(gestes.flatMap((g) => inactifs[g] ?? []))].map((r) => `${gestes.filter((g) => inactifs[g] === r).join(', ')} : ${r}`)
  return (
    <ChoixDuDossier.Provider value={codes}><div className="rig-proc__corps rig-eg" data-forme="Fiche" ref={rouges.racine}>
      {/* Le passeport et les sections en blocs, deux panneaux (FicheSommaire.tsx) ; une autre fiche ouverte repart de sa premiere section. */}
      <FicheSommaire key={`${sel.groupe}|${sel.id ?? sel.i}`} sections={d.sections} saisies={saisies} lecture={lecture} fiche={fiche}
                     erreurs={{ ...rouges.erreurs, ...enErreurs(choix) }} tourRouges={rouges.tour} changer={changer} etiquette={`${d.titre} — ${nom}`}
                     sectionGardee={section?.fiche === cleFiche(sel) ? section.titre : undefined}
                     surSection={(titre) => { if (section?.fiche !== cleFiche(sel) || section.titre !== titre) poserSection({ fiche: cleFiche(sel), titre }) }}
                     passeport={{
                       procedure: d.titre, nom, precisions: fiche?.precisions ?? sel.precisions, retour: fermer,
                       // Ouverte par un autre ecran, ou sortie de la liste par son geste (radiee) : aucune ligne ne dit l'etat, un point sans mot n'apprend rien.
                       etat: (etat || sel.etat) && <PointEtat teinte={teinteEtat(etat)}>{etat?.libelle ?? sel.etat}</PointEtat>,
                       source: fiche ? `Fiche lue dans la base du greffe${vue?.greffe ? ` ${vue.greffe}` : ''}.` : null,
                     }}
                     entete={<>
                       <AvisCroises choix={choix} />
                       {fiche?.lectureSeule && fiche.motif
                         ? <p className="rig-eg-note rig-eg-effet" role="note">Fiche en lecture seule : {fiche.motif}.</p>
                         : lecture && !fiche && <p className="rig-eg-note" role="note">Fiche figée ({etat?.libelle ?? sel.etat}) : elle s’ouvre en lecture seule.</p>}
                       {!lecture && fiche?.effet && <p className="rig-eg-note rig-eg-effet" role="note">{fiche.effet}</p>}
                       {raisons.map((r) => <p key={r} className="rig-eg-note" role="note">{r}</p>)}
                       {vueFiche && vueFiche.mode !== 'base' && vueFiche.message && <p className="rig-eg-note" role="note">{vueFiche.message}</p>}
                     </>}>
        <Annonce texte={annonce} />
        {question !== null && (
          <PiedListe>
            <span className="rig-eg-lot" role="alertdialog" aria-label={`Confirmer « ${question} »`}>
              <span className="rig-eg-lot__compte">{d.confirmations![question]!.replace('{lignes}', `« ${nom} »`)}</span>
              <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={() => { poserAttente(null); agir(question, sel, fiche, saisies) }}>Oui</button>
              <button type="button" className="rig-lm-outil" onClick={() => poserAttente(null)}>Non</button>
            </span>
          </PiedListe>
        )}
        {question === null && (enregistrable || gestes.length > 0) && (
          <PiedListe>
            {enregistrable && (
              <div className="rig-eg-principaux">
                <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={enregistrer}>Enregistrer</button>
                <button type="button" className="rig-lm-outil" onClick={verifier}
                        title="Contrôle la fiche sans rien enregistrer">Vérifier</button>
                {Object.keys(changes).length > 0 && (
                  <button type="button" className="rig-lm-outil" title="Remet les valeurs de la base ; rien n’est enregistré"
                          onClick={() => { poserSaisies(() => ({})); rouges.poser({}); annoncer(null) }}>Abandonner la saisie</button>
                )}
              </div>
            )}
            {gestes.map((g) => (
              <button key={g} type="button" className="rig-lm-outil" disabled={!!inactifs[g]} title={inactifs[g]} onClick={() => { if (rouges.retenir(choix, annoncer)) return; if (aConfirmer(g)) poserAttente({ fiche: cleFiche(sel), geste: g }); else agir(g, sel, fiche, saisies) }}>{g}</button>
            ))}
          </PiedListe>
        )}
      </FicheSommaire>
    </div>{lot}</ChoixDuDossier.Provider>
  )
}

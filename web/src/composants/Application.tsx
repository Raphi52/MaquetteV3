// L'APPLICATION ENTIERE de RIG V3 : ce que Components/Pages/Home.razor rendait,
// porte en React au lot 2 du plan « finir le passage a React » (19/11/2026).
// Home.razor n'est plus qu'une COQUILLE : elle monte cette ile avec la vue que
// calcule SessionPlanTravail (Pont/PlanTravail.cs et PlanTravailVue.cs) et
// recoit les gestes par deux rappels :
//   geste -> l'accueil (SessionAccueil.Agir, lot 1 : barre, menu, tuiles) ;
//   plan  -> le plan de travail (SessionPlanTravail.Jouer : onglets, ecrans,
//            visionneuse, saisie guidee, modales).
// Les ecrans de src/ecrans/ sont montes DIRECTEMENT par l'aiguillage
// (src/plan/Aiguillage.tsx), sans plus repasser par leurs coquilles .razor.

import { useCallback, useEffect, useMemo, useReducer, useRef, useState } from 'react'
import { Accueil } from './Accueil'
import { BarreJarvitel } from './BarreJarvitel'
import { BarreRig } from './BarreRig'
import { ThemeRig } from './ThemeRig'
import type { GesteIle } from '../accueil/types'
import { ecouterEchap } from '../plan/clavier'
import { EcritureCourrier, EnvoiMail, Impression, MenuNoeud, Nouveau } from '../plan/Modales'
import { SortiePieces } from '../plan/SortiePieces'
import { Palette } from './Palette'
import { SignalementDefaut, type EcranOuvert } from './SignalementDefaut'
import { appeler } from '../pont'
import { Procedure } from '../plan/Procedure'
import { SaisieCourante, SaisieDeLEcran } from '../brouillons'
import { ecranNeuf, garderEcrans, type EcranGarde } from '../plan/ecransGardes'
import { RepartirAVide } from '../plan/Reprise'
import { AFFAIRE, AnnexesDeLaPage, SIGNALEMENT, SaisiesAnnexes } from '../plan/saisiesAnnexes'
import { DepotSaisies } from '../saisies'
import type { GestePlan, VueApplication } from '../plan/types'
import { Visionneuse } from '../plan/Visionneuse'

/** Ce que React passe au rappel « plan » (GestePlan cote C#). */
export interface GestePlanIle {
  nom: string
  valeur: unknown
  numero: number
}

export interface ProprietesApplication {
  vue: VueApplication
  geste: (g: GesteIle) => unknown
  plan: (g: GestePlanIle) => unknown
  /** Le C# garde les saisies commencees (Pont/Racines.cs) : la page les lit avant de monter ses ecrans. */
  saisies?: boolean
}

export function Application({ vue, geste, plan, saisies = false }: ProprietesApplication) {
  // UNE VUE PERIMEE N'EST JAMAIS AFFICHEE. Chaque geste du plan de travail
  // part numerote ; la vue dit le dernier numero joue par le C#. Tant que la
  // reponse au DERNIER geste n'est pas arrivee, la page garde la vue qu'elle
  // montre : deux frappes rapides (« a » puis « ab ») ne font pas reapparaitre
  // « a » dans le champ, une frise ne revient pas en arriere entre deux clics.
  const envoye = useRef(0)
  const montree = useRef(vue)
  const [, redessiner] = useReducer((n: number) => n + 1, 0)
  if (vue.geste >= envoye.current) montree.current = vue
  const v = montree.current

  const planCourant = useRef(plan)
  useEffect(() => { planCourant.current = plan }, [plan])
  const gestePlan = useCallback<GestePlan>((nom, valeur) => {
    const numero = ++envoye.current
    Promise.resolve(planCourant.current({ nom, valeur: valeur ?? null, numero })).catch((erreur: unknown) => {
      // Le C# a retenu le numero avant d'echouer ; on cesse d'attendre sa vue.
      console.error('[plan] geste en échec', nom, erreur)
      envoye.current = 0
      redessiner()
    })
  }, [])

  // Echap ferme ce qui est ouvert, du plus interieur au plus exterieur.
  useEffect(() => ecouterEchap(() => gestePlan('echap')), [gestePlan])

  // Ctrl K ouvre la PALETTE depuis n'importe quel ecran (Palette.tsx), dans la
  // fenetre principale. Un ecran qui garde Ctrl K pour sa propre recherche
  // (Commandes web) l'a deja prise : il ecoute a la capture et appelle
  // preventDefault. Palette ouverte, c'est elle qui repond a la touche.
  const paletteOuverte = useRef(false)
  paletteOuverte.current = v.palette !== null
  const barre = v.barre
  useEffect(() => {
    if (!barre) return
    const surTouche = (e: KeyboardEvent) => {
      if (!(e.ctrlKey || e.metaKey) || e.key.toLowerCase() !== 'k' || e.defaultPrevented || paletteOuverte.current) return
      e.preventDefault()
      gestePlan('paletteOuvrir')
    }
    window.addEventListener('keydown', surTouche)
    return () => window.removeEventListener('keydown', surTouche)
  }, [barre, gestePlan])

  // SOC-026 CA06 (lot 17) : a la premiere ouverture de la V3 par l'agent -- sur ce serveur RDS ou un autre, la
  // preference AideVue le suit (Pont/EcranAide.cs) --, l'aide « Premiers pas » s'ouvre d'elle-meme, une fois,
  // dans la fenetre principale. Une reponse qui n'arrive pas est dite, pas avalee : l'accueil reste utilisable.
  useEffect(() => {
    if (!barre) return
    let vivant = true
    appeler<string | null>('EcranAide.AOuvrirAuDemarrage')
      .then((code) => { if (vivant && code) gestePlan('ouvrirCode', code) })
      .catch((erreur: unknown) => console.error('[aide] première ouverture non lue', erreur))
    return () => { vivant = false }
  }, [barre, gestePlan])

  // SOC-022 CA06 (lot 17) : l'ecran d'ou l'agent signale un defaut (bouton de l'en-tete, Ctrl Maj D, barre de Jarvitel).
  const ecranOuvert: EcranOuvert = v.dossier ? { nom: `Page du dossier ${v.dossier.numero}`, code: 'DOSSIER' }
    : v.proc ? { nom: v.proc.libelle, code: v.proc.code }
    : { nom: 'Accueil', code: null }

  // Le dernier defilement de la zone des etapes deja joue : tenu ici, il
  // survit a la fermeture et a la reouverture des etapes.
  const defilementJoue = useRef(vue.defilement?.numero ?? 0)

  // Les ecrans des onglets ouverts, et ceux dont la saisie n'est pas finie (ecransGardes.ts).
  const ecrans = useRef<EcranGarde[]>([])
  // Aucun ecran avant les saisies gardees : il nait avec la sienne (src/saisies.ts).
  const [depot, poserDepot] = useState<DepotSaisies | null>(null)
  useEffect(() => {
    if (!saisies) return
    let vivant = true
    void DepotSaisies.ouvrir().then((d) => { if (vivant) poserDepot(d) })
    return () => { vivant = false }
  }, [saisies])
  if (!saisies || depot) garderEcrans(ecrans.current, v.onglets ?? [], v.proc, depot)
  const abandonnees = useRef(new WeakSet<SaisieDeLEcran>())
  const repartir = useCallback((saisie: SaisieDeLEcran, illisible = false) => {
    const g = ecrans.current.find((x) => x.saisie === saisie)
    if (!g) return
    abandonnees.current.add(saisie)
    const gardee = depot?.prendre(g.proc.code, g.contexte)
    if (illisible) ecrans.current = ecrans.current.map((x) => (x === g ? { ...ecranNeuf(g.proc, new SaisieDeLEcran(gardee, true)), ouvert: g.ouvert } : x))
    else {
      saisie.abandonner()
      depot?.deposer(g.proc.code, g.contexte, null)
      ecrans.current = ecrans.current.filter((x) => x !== g)
    }
    redessiner()
  }, [depot])
  // Ce qui est commence dans une affaire (le Fil) revient avec elle ; la phrase de « Signaler un défaut » et le complement
  // d'un signalement, avec leur boite (saisiesAnnexes.ts).
  const annexes = useMemo(() => new SaisiesAnnexes(depot), [depot])
  const affaire = v.dossier?.numero ?? null
  const affaireMontree = useRef(affaire)
  affaireMontree.current = affaire
  const repartirAnnexe = (ecran: string, contexte: string) => () => { annexes.oublier(ecran, contexte); redessiner() }
  // Un objet neuf a chaque dessin, expres : la page redessinee peut avoir change la saisie d'un objet.
  const annexesDeLaPage = { de: (ecran: string, contexte: string) => annexes.de(ecran, contexte), repartir: repartirAnnexe }
  // Une autre fenetre, ou le serveur revenu d'une panne : l'ecran d'ici qui n'a rien commence reprend ce qui est garde.
  useEffect(() => depot?.ecouter((c) => {
    if (annexes.changee(c.ecran, c.contexte, c.quoi, c.refus, c.ecran === AFFAIRE && c.contexte === affaireMontree.current)) redessiner()
    const g = ecrans.current.find((x) => x.proc.code === c.ecran && x.contexte === c.contexte)
    if (!g) return
    if (c.quoi === 'jugee') { g.saisie.juger(c.refus); return }
    if (g.ouvert && (g.saisie.enCours() || c.quoi === 'effacee')) return
    ecrans.current = ecrans.current.filter((x) => x !== g)
    redessiner()
  }), [annexes, depot])

  // Le C# sait quels onglets portent une saisie en cours : il ne les sort pas dans une autre fenetre, dont la page neuve ne l'aurait pas
  // (Pont/PlanTravail.cs, DetacherOnglet), et garde la fenetre d'un onglet sorti qui en porte une (FenetreVue). Une saisie gardee en entier
  // suit son onglet : elle ne le retient pas.
  const ouverts = ecrans.current.filter((g) => g.ouvert)
  const annoncees = useRef('')
  const annoncer = useCallback(() => {
    const codes = [...new Set([
      ...ecrans.current.filter((g) => g.ouvert && g.saisie.enCours() && !(depot && g.saisie.entiere())).map((g) => g.proc.code),
      ...annexes.affairesRetenues().map((numero) => 'AFFAIRE:' + numero),
    ])].sort()
    if (codes.join() === annoncees.current) return
    annoncees.current = codes.join()
    gestePlan('saisiesEnCours', codes)
  }, [annexes, depot, gestePlan])
  // Chaque changement part au C#, qui le retient aussitot et le groupe (Pont/SaisiesServeur.cs). Une fois par tour de boucle : un geste qui
  // change plusieurs brouillons n'en depose que le resultat.
  const aDeposer = useRef(new Set<EcranGarde>())
  const deposer = useCallback((g: EcranGarde) => {
    if (!depot || aDeposer.current.has(g)) return
    aDeposer.current.add(g)
    queueMicrotask(() => {
      aDeposer.current.delete(g)
      const contenu = g.saisie.contenu()
      if (contenu !== undefined && !abandonnees.current.has(g.saisie)) depot.deposer(g.proc.code, g.contexte, contenu, g.saisie.prendrePresse())
    })
  }, [depot])
  const suivis = ouverts.map((g) => g.id).join()
  useEffect(() => {
    annexes.surChangement = annoncer
    annoncer()
    const fins = ecrans.current.map((g) => {
      deposer(g)   // un ecran a pu commencer sa saisie en se montant, avant cette ecoute
      return g.saisie.abonner(() => { deposer(g); annoncer() })
    })
    return () => { for (const fin of fins) fin() }
  }, [annoncer, deposer, annexes, suivis])

  return (
    <div data-rig-theme={v.theme}
         style={{ background: 'var(--rig-fond)', color: 'var(--rig-texte)', height: '100vh', overflow: 'hidden', display: 'flex', flexDirection: 'column' }}>
      <div className="rig-filet-marque"></div>
      <ThemeRig theme={v.theme} fondUni={v.fondUni} panneaux={v.panneaux} icones={v.icones} tailleTextes={v.tailleTextes} />
      {/* JARVITEL, AU-DESSUS DES ONGLETS (14/12/2026) : son champ toujours visible,
          l'echange se deplie dessous sans couvrir la fenetre d'un voile ; au bout
          de la ligne, les boutons de la fenetre. */}
      {v.barre && <BarreJarvitel ecran={ecranOuvert} geste={geste} depot={depot} />}
      {/* LA BARRE DES ONGLETS, « comme Brave » : les onglets (glisser pour
          reordonner, hors de la fenetre pour sortir l'onglet sur un autre
          ecran). */}
      {v.barre && <BarreRig onglets={v.onglets} finsDeGlisse={v.finsDeGlisse} accueil={!v.proc && !v.dossier}
                            geste={geste} plan={gestePlan} />}
      {v.avisOnglets && <p className="rig-avis-onglets" role="alert">{v.avisOnglets}</p>}
      {/* Ouverte depuis la barre de l'accueil, la palette est la liste deroulante
          de cette barre : c'est l'accueil qui la dessine. */}
      {v.accueil && <Accueil vue={v.accueil} geste={geste} theme={v.theme} couvert={Boolean(v.proc || v.dossier)} palette={v.palette?.ancree ? v.palette : null} plan={gestePlan} ecranScanners={v.ecranParametres} />}
      {/* ECRANS DE PROCEDURE : le cadre est commun, l'ecran vient de l'aiguillage.
          Ceux des onglets ouverts, et ceux dont la saisie n'est pas finie, restent
          montes, caches hors de leur onglet (ecransGardes.ts). */}
      {ecrans.current.map((g) => (
        <Procedure key={g.id} proc={g.proc} plan={gestePlan} cachee={!g.ouvert || g.proc.code !== v.proc?.code}
                   saisie={g.saisie} repartir={repartir} />
      ))}
      {/* VISIONNEUSE DOCUMENTAIRE (esprit VGED) */}
      {/* Les raccourcis d'une lettre de l'affaire ne jouent que si rien n'est ouvert par-dessus. */}
      {v.dossier && (!saisies || depot) && (
        <SaisieCourante.Provider value={annexes.de(AFFAIRE, v.dossier.numero)}><RepartirAVide.Provider value={repartirAnnexe(AFFAIRE, v.dossier.numero)}>
          <Visionneuse dossier={v.dossier} pagination={v.pagination} defilement={v.defilement}
                       defilementJoue={defilementJoue} plan={gestePlan}
                       clavier={!(v.palette || v.impression || v.envoiMail || v.nouveau || v.menuNoeud || v.ecritureCourrier || v.sortiePieces)} />
        </RepartirAVide.Provider></SaisieCourante.Provider>
      )}
      {v.impression && <Impression vue={v.impression} plan={gestePlan} />}
      {v.envoiMail && <EnvoiMail vue={v.envoiMail} plan={gestePlan} />}
      {v.ecritureCourrier && <EcritureCourrier vue={v.ecritureCourrier} plan={gestePlan} />}
      {v.sortiePieces && <SortiePieces vue={v.sortiePieces} plan={gestePlan} />}
      {v.nouveau && <Nouveau vue={v.nouveau} plan={gestePlan} />}
      {v.menuNoeud && <MenuNoeud vue={v.menuNoeud} plan={gestePlan} />}
      {/* LA PALETTE Ctrl K, par-dessus tout le reste (sauf accrochee a la barre de l'accueil). */}
      {v.palette && !(v.palette.ancree && v.accueil) && <Palette vue={v.palette} plan={gestePlan} />}
      {/* SIGNALER UN DEFAUT (SOC-022 CA06) : fermee tant que l'agent ne l'ouvre pas, dans chaque fenetre. */}
      <SaisieCourante.Provider value={annexes.de(SIGNALEMENT, '')}><RepartirAVide.Provider value={repartirAnnexe(SIGNALEMENT, '')}>
        <AnnexesDeLaPage.Provider value={annexesDeLaPage}><SignalementDefaut ecran={ecranOuvert} /></AnnexesDeLaPage.Provider>
      </RepartirAVide.Provider></SaisieCourante.Provider>
    </div>
  )
}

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

import { useCallback, useEffect, useReducer, useRef, useState } from 'react'
import { Accueil } from './Accueil'
import { BarreJarvitel } from './BarreJarvitel'
import { BarreRig } from './BarreRig'
import { ThemeRig } from './ThemeRig'
import type { GesteIle } from '../accueil/types'
import { ecouterEchap } from '../plan/clavier'
import { EcritureCourrier, EnvoiMail, Impression, MenuNoeud, Nouveau } from '../plan/Modales'
import { Palette } from './Palette'
import { SignalementDefaut, type EcranOuvert } from './SignalementDefaut'
import { appeler } from '../pont'
import { Procedure } from '../plan/Procedure'
import { SaisieCourante, SaisieDeLEcran } from '../brouillons'
import { garderEcrans, type EcranGarde } from '../plan/ecransGardes'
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
}

export function Application({ vue, geste, plan }: ProprietesApplication) {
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
      console.error('[plan] geste en echec', nom, erreur)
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
      .catch((erreur: unknown) => console.error('[aide] premiere ouverture non lue', erreur))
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
  garderEcrans(ecrans.current, v.onglets ?? [], v.proc)
  const repartir = useCallback((saisie: SaisieDeLEcran) => {
    saisie.abandonner()
    ecrans.current = ecrans.current.filter((g) => g.saisie !== saisie)
    redessiner()
  }, [])
  // Ce qui est commence dans une affaire (le Fil), range par code d'onglet : il revient avec elle.
  const [affaires] = useState(() => new SaisieDeLEcran())

  // Le C# sait quels onglets portent une saisie en cours : il ne les sort pas dans une autre fenetre, dont la page neuve ne l'aurait pas
  // (Pont/PlanTravail.cs, DetacherOnglet), et garde la fenetre d'un onglet sorti qui en porte une (FenetreVue).
  const ouverts = ecrans.current.filter((g) => g.ouvert)
  const annoncees = useRef('')
  const annoncer = useCallback(() => {
    const codes = [...new Set([
      ...ecrans.current.filter((g) => g.ouvert && g.saisie.enCours()).map((g) => g.proc.code),
      ...affaires.cles().map((cle) => cle.split('\u0000')[0]!),
    ])].sort()
    if (codes.join() === annoncees.current) return
    annoncees.current = codes.join()
    gestePlan('saisiesEnCours', codes)
  }, [affaires, gestePlan])
  const suivis = ouverts.map((g) => g.id).join()
  useEffect(() => {
    annoncer()
    const fins = [affaires, ...ecrans.current.map((g) => g.saisie)].map((s) => s.abonner(annoncer))
    return () => { for (const fin of fins) fin() }
  }, [annoncer, affaires, suivis])

  return (
    <div data-rig-theme={v.theme}
         style={{ background: 'var(--rig-fond)', color: 'var(--rig-texte)', height: '100vh', overflow: 'hidden', display: 'flex', flexDirection: 'column' }}>
      <div className="rig-filet-marque"></div>
      <ThemeRig theme={v.theme} panneaux={v.panneaux} icones={v.icones} />
      {/* JARVITEL, AU-DESSUS DES ONGLETS (14/12/2026) : son champ toujours visible,
          l'echange se deplie dessous sans couvrir la fenetre d'un voile ; au bout
          de la ligne, la roue « Paramètres » et les boutons de la fenetre. */}
      {v.barre && <BarreJarvitel ecran={ecranOuvert} ecranParametres={v.ecranParametres} geste={geste} plan={gestePlan} />}
      {/* LA BARRE DES ONGLETS, « comme Brave » : les onglets (glisser pour
          reordonner, hors de la fenetre pour sortir l'onglet sur un autre
          ecran). */}
      {v.barre && <BarreRig onglets={v.onglets} finsDeGlisse={v.finsDeGlisse} accueil={!v.proc && !v.dossier}
                            geste={geste} plan={gestePlan} />}
      {v.avisOnglets && <p className="rig-avis-onglets" role="alert">{v.avisOnglets}</p>}
      {/* Ouverte depuis la barre de l'accueil, la palette est la liste deroulante
          de cette barre : c'est l'accueil qui la dessine. */}
      {v.accueil && <Accueil vue={v.accueil} geste={geste} theme={v.theme} couvert={Boolean(v.proc || v.dossier)} palette={v.palette?.ancree ? v.palette : null} plan={gestePlan} />}
      {/* ECRANS DE PROCEDURE : le cadre est commun, l'ecran vient de l'aiguillage.
          Ceux des onglets ouverts, et ceux dont la saisie n'est pas finie, restent
          montes, caches hors de leur onglet (ecransGardes.ts). */}
      {ecrans.current.map((g) => (
        <Procedure key={g.id} proc={g.proc} plan={gestePlan} cachee={!g.ouvert || g.proc.code !== v.proc?.code}
                   saisie={g.saisie} repartir={repartir} />
      ))}
      {/* VISIONNEUSE DOCUMENTAIRE (esprit VGED) */}
      {/* Les raccourcis d'une lettre de l'affaire ne jouent que si rien n'est ouvert par-dessus. */}
      {v.dossier && (
        <SaisieCourante.Provider value={affaires}>
          <Visionneuse dossier={v.dossier} pagination={v.pagination} defilement={v.defilement}
                       defilementJoue={defilementJoue} plan={gestePlan}
                       clavier={!(v.palette || v.impression || v.envoiMail || v.nouveau || v.menuNoeud || v.ecritureCourrier)} />
        </SaisieCourante.Provider>
      )}
      {v.impression && <Impression vue={v.impression} plan={gestePlan} />}
      {v.envoiMail && <EnvoiMail vue={v.envoiMail} plan={gestePlan} />}
      {v.ecritureCourrier && <EcritureCourrier vue={v.ecritureCourrier} plan={gestePlan} />}
      {v.nouveau && <Nouveau vue={v.nouveau} plan={gestePlan} />}
      {v.menuNoeud && <MenuNoeud vue={v.menuNoeud} plan={gestePlan} />}
      {/* LA PALETTE Ctrl K, par-dessus tout le reste (sauf accrochee a la barre de l'accueil). */}
      {v.palette && !(v.palette.ancree && v.accueil) && <Palette vue={v.palette} plan={gestePlan} />}
      {/* SIGNALER UN DEFAUT (SOC-022 CA06) : fermee tant que l'agent ne l'ouvre pas, dans chaque fenetre. */}
      <SignalementDefaut ecran={ecranOuvert} />
    </div>
  )
}

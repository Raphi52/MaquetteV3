// Ecran PROC_MODELES_COURRIERS « Modèles de courriers » : ecran NEUF de la V3 (conv-3050, 21/12/2026 ; branche sur les modeles du greffe, conv-3072,
// 22/12/2026). Sans origine RIG v2 a recopier : RIG v2 faisait modifier le texte d'une maquette dans Word, ce que les greffes ne veulent plus.
//
// L'ECRAN EST LA FEUILLE IMPRIMEE (demande du 21/12/2026 : « ce que j'ai a l'ecran doit ressembler exactement a ce qui va sortir de l'imprimante ») :
// l'agent ecrit sur la page du vrai modele, remplie avec un vrai dossier. L'ecran, l'essai et l'impression passent par la meme mise en page
// (modelesCourriers/page.ts) et le meme moteur (la page elle-meme, Pont/EcranModelesCourriers.cs), jamais par Word.
//
// Qui fait quoi : modele.ts lit et reecrit le texte du modele sans le traduire ; page.ts le met en page ; editeur.ts porte les gestes (ecrire, gras, listes,
// champs, annuler) ; le serveur (Serveur/Socle/Editions/ModelesCourriers.cs) remplit la lettre avec les donnees du dossier, compte les passages communs et
// garde les versions. Ici : les appels, et le dessin.
//
// LE DOCK (conv-3082, 22/12/2026, choisi par l'utilisateur parmi six maquettes) : l'accueil, applique aux courriers. La recherche en haut, la lettre au
// milieu, sur le fond du theme ; a gauche les modeles et les versions, a droite l'essai et ce qu'on fait de la lettre ; en bas, dix familles
// (modelesCourriers/BarreFamilles.tsx, familles.ts). Les pieces : Cartes.tsx ; les formes : habit.ts.
//
//  - un CHAMP est une pastille qu'on ne casse pas en tapant ; elle montre la valeur du dossier, comme sur le papier. « { » ouvre la liste ;
//  - un PASSAGE COMMUN (un paragraphe que d'autres modeles portent aussi) modifie se change, au choix de l'agent, dans ce courrier ou dans tous ;
//  - l'ESSAI remplit la lettre avec les derniers vrais courriers du modele et dit ce qui cloche (champ vide, adresse trop longue, page de plus) ;
//  - chaque enregistrement est une VERSION, qu'on retablit ;
//  - un COURRIER NEUF part d'une page blanche ou de la copie de la lettre ouverte (conv-3072) : il ne vit que dans la V3, se remplit avec n'importe quel dossier
//    de son genre (affaire, procedure collective, registre), et les agents le trouvent dans ces dossiers des sa creation.
//
// LE PROGRAMME ROUVERT (plan-faba250a, lot 6, 22/12/2026) : la lettre en cours revient avec ses changements. Seuls les passages changes sont gardes
// (modelesCourriers/reprise.ts), reposes sur la derniere version du modele : ce qu'un collegue y a enregistre entre-temps reste.

import { useCallback, useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react'
import { createPortal } from 'react-dom'
import { FondTheme } from '../accueil/FondTheme'
import { fondDe } from '../accueil/fond/themes'
import { fondUniAffiche, habitAffiche, suivreApparence, useApparence } from '../accueil/nouveau/apparence'
import { Objet } from '../accueil/nouveau/dessins'
import { useBrouillon, useFinDeSaisie, useRepere } from '../brouillons'
import { EcranVisible } from '../plan/visibilite'
import { appeler } from '../pont'
import { MosaiqueDe } from './guichet/MosaiqueDe'
import { BarreFamilles } from './modelesCourriers/BarreFamilles'
import { Carte, Geste, LigneModele, ListeModeles, parcourir, pluriel, type ModeleResume } from './modelesCourriers/Cartes'
import { Editeur, dessinerLettre, type ChampAPoser, type MenuChamps, type StyleAuCurseur } from './modelesCourriers/editeur'
import { FAMILLES, rangFamille } from './modelesCourriers/familles'
import { Genres, genre, type Entite } from './modelesCourriers/genres'
import { Habit } from './modelesCourriers/habit'
import { lireModele, plier, reperesEntiers, resume, type Changements } from './modelesCourriers/modele'
import { preparerPolices, zonesTropPleines, type Feuille } from './modelesCourriers/page'
import { appliquer, comparer, couper, reunir, type LettreGardee } from './modelesCourriers/reprise'

interface Version { numero: number; auteur: string; le: string | null; resume: string }
interface Image { nom: string; donnees: string }
/** « E448… » : un courrier deja demande ; « D279… » : un dossier du greffe. */
interface Dossier { cle: string; libelle: string; demande: string; le: string | null }
interface Modele {
  code: string; libelle: string; styles: string; corps: string; version: number; derniere: number; versions: Version[]
  images: Image[]; fusion: Image[]; dossiers: Dossier[]; peutModifier: boolean; entite?: Entite | null; retire?: boolean
}
interface Lettre {
  dossier: string; motif: string | null; corps: string; entete: string | null; images: Image[]
  champs: { etape: string; operation: string; ult: string; valeur: string }[]
}
interface Vue { mode: string; message: string | null; modeles: ModeleResume[] }
interface Resultat { ok: boolean; message: string; version: { numero: number; autresModeles: string[] } | null }

/** Le courrier a creer, tel que l'agent le remplit : la copie de la lettre ouverte, une page a l'en-tete du greffe ou une page blanche. */
interface Creation { nom: string; depart: 'copie' | 'entete' | 'blanche'; entite: Entite | null }

/** Un dossier essaye : ses pages, et ce qui cloche. */
interface Essai { dossier: Dossier; pages: number; problemes: string[] }

/** Au-dela, la liste des modeles trouves demande de preciser ; et ce que montre la carte des plus envoyes. */
const TROUVES_AU_PLUS = 200, PLUS_ENVOYES = 60

/** Le genre de dossier que les champs d'une lettre demandent (etapes du dossier, Serveur/Socle/Editions/CourriersNeufs.cs) : propose, l'agent en decide. */
function genreDe(m: Modele): Entite | null {
  if (m.entite) return m.entite
  if (/\{~\s*(enteteEditionRcs|caractéristiques|greffe)\b/i.test(m.corps)) return 'DOSSIER_RCS'
  if (/\{~\s*(Instance|Partie|appel affaire|décision judiciaire)/i.test(m.corps)) return 'INSTANCE'
  return /\{~\s*(Affichage|Organes)/i.test(m.corps) ? 'PROC_COLL' : null
}

/** Les balises que tout modele peut porter : elles viennent du greffe ou de la demande, pas du dossier. */
const BalisesDuGreffe: readonly { brut: string; libelle: string }[] = [
  { brut: '(Date)', libelle: 'Date du jour' },
  { brut: '(VilleMin)', libelle: 'Ville du greffe' },
  { brut: '(TypeEtNomGreffeMin)', libelle: 'Nom du greffe' },
  { brut: '(TypeEtNomTribunalMin)', libelle: 'Nom du tribunal' },
  { brut: '(AdresseMin)', libelle: 'Adresse du greffe' },
  { brut: '(DesignationDestinataire)', libelle: 'Destinataire' },
  { brut: '(AdresseDestinataire)', libelle: 'Adresse du destinataire' },
  { brut: '(ReferenceDestinataire)', libelle: 'Références du destinataire' },
]
/** Ajoutees au texte envoye au serveur pour connaitre leur valeur, retirees de la lettre rendue. */
const Sondes = `<div data-rv-sondes>${BalisesDuGreffe.map((b, i) => `<span data-rv-sonde="${i}">${b.brut}</span>`).join('')}</div>`

const jour = (iso: string) => new Date(iso).toLocaleDateString('fr-FR')
const quand = (iso: string) => new Date(iso).toLocaleString('fr-FR', { dateStyle: 'short', timeStyle: 'short' })
const table = (images: readonly Image[]) => new Map(images.map((i) => [i.nom.toLowerCase(), i.donnees]))
const Sans: StyleAuCurseur = { gras: false, italique: false, souligne: false, puces: false, numeros: false }

/** Les champs dont le nom, la valeur, l'operation ou le groupe contient le texte tape. */
function filtrer(champs: readonly ChampAPoser[], texte: string): ChampAPoser[] {
  const f = plier(texte)
  return champs.filter((c) => plier(`${c.libelle} ${c.valeur} ${c.donnee?.operation ?? ''} ${c.groupe}`).includes(f)).slice(0, 80)
}

/** Separe les sondes de la lettre : la lettre seule, et la valeur de chaque balise du greffe. */
function sansSondes(corps: string): { corps: string; valeurs: string[] } {
  const i = corps.lastIndexOf('<div data-rv-sondes>')
  if (i < 0) return { corps, valeurs: [] }
  const d = new DOMParser().parseFromString(corps.slice(i), 'text/html')
  return {
    corps: corps.slice(0, i),
    valeurs: BalisesDuGreffe.map((_, n) => (d.querySelector(`[data-rv-sonde="${n}"]`)?.innerHTML ?? '').replace(/<br\s*\/?>/gi, ' ').replace(/<[^>]*>/g, '').trim()),
  }
}

export function EcranModelesCourriers() {
  const [vue, setVue] = useState<Vue | null>(null)
  const [recherche, setRecherche] = useRepere('recherche', '')
  const [modele, setModele] = useState<Modele | null>(null)
  const [ouverture, setOuverture] = useState<string | null>(null)
  const [enAttente, setEnAttente] = useState<string | null>(null)
  const [dossier, setDossier] = useRepere<string | null>('dossier de la lettre', null)
  /** Les dossiers que l'agent a cherches pour ce courrier, avant ceux que le serveur propose. */
  const [trouves, setTrouves] = useState<readonly Dossier[]>([])
  const [autre, setAutre] = useState('')
  const [creation, setCreation] = useBrouillon<Creation | null>('courrier neuf', null)
  const [retrait, setRetrait] = useState(false)
  const [lettre, setLettre] = useState<Lettre | null>(null)
  const [communs, setCommuns] = useState<ReadonlyMap<number, number>>(new Map())
  const [ecarts, setEcarts] = useState<Changements | null>(null)
  /** Ce que l'agent a change dans la lettre ouverte : une seule a la fois. */
  const [gardee, setGardee] = useBrouillon<LettreGardee | null>('lettre', null)
  const finDeSaisie = useFinDeSaisie()
  const [pages, setPages] = useState(1)
  const [fois, setFois] = useState(1)
  const [menu, setMenu] = useState<MenuChamps | null>(null)
  const [choix, setChoix] = useState(0)
  const [style, setStyle] = useState<StyleAuCurseur>(Sans)
  const [gestes, setGestes] = useState({ annuler: false, retablir: false })
  const [repere, setRepere] = useRepere('repères affichés', false)
  const [finale, setFinale] = useState(false)
  const [message, setMessage] = useState<string | null>(null)
  const [confirmer, setConfirmer] = useState(false)
  const [partout, setPartout] = useState<boolean | null>(null)
  const [occupe, setOccupe] = useState(false)
  const [essais, setEssais] = useState<Essai[] | null>(null)
  const [essaiPerime, setEssaiPerime] = useState(false)
  const [echelle, setEchelle] = useState(1)
  const [cherche, setCherche] = useState(false)
  /** Combien de fois la feuille est passee a l'imprimante de l'ecran (lettre finale, PDF) : chaque fois, un reflet la traverse. */
  const [reflet, setReflet] = useState(0)
  const { theme } = useApparence(), habit = useSyncExternalStore(suivreApparence, habitAffiche), visible = useContext(EcranVisible)

  const cadre = useRef<HTMLElement>(null)
  const trouvailles = useRef<HTMLDivElement>(null)
  const defile = useRef<HTMLDivElement>(null)
  const hote = useRef<HTMLDivElement>(null)
  const hoteFinale = useRef<HTMLDivElement>(null)
  const hoteImpression = useRef<HTMLDivElement>(null)
  const hoteEssai = useRef<HTMLDivElement>(null)
  const editeur = useRef<Editeur | null>(null)
  const suite = useRef<number | undefined>(undefined)
  // Lus par les rappels de l'editeur, poses une fois par modele. La liste des champs et la ligne choisie telles qu'elles sont A L'INSTANT : plusieurs touches
  // peuvent arriver avant le rendu suivant (frappe rapide), et « Entrée » doit prendre dans la liste que la derniere lettre a filtree.
  const vif = useRef({ filtre: '', choix: 0, champs: [] as ChampAPoser[], communs })
  const demande = useRef(0)
  /** La version remise dans la lettre et son texte : enregistree sans autre changement, la nouvelle version dit d'ou elle vient. */
  const remise = useRef<{ numero: number; corps: string } | null>(null)
  /** Le modele tel que l'editeur l'a ouvert, en morceaux : ce a quoi la saisie se compare. */
  const depart = useRef<string[]>([])
  /** La saisie a reposer sur le modele qu'on ouvre ; <c>ancienne</c> : le texte sur lequel elle a ete ecrite, quand une version l'a suivi. */
  const aReprendre = useRef<{ gardee: LettreGardee; ancienne: string | null } | null>(null)

  // ------------------------------------------------------------------ la liste et l'ouverture

  useEffect(() => {
    let vivant = true
    appeler<Vue>('EcranModelesCourriers.Ouvrir')
      .then((v) => {
        if (!vivant) return
        setVue(v)
        const premier = gardee?.code ?? v.modeles[0]?.code
        if (premier) void ouvrir(premier, gardee)
      })
      .catch(() => { if (vivant) setVue({ mode: 'erreur', message: 'Les modèles n’ont pas pu être lus.', modeles: [] }) })
    return () => { vivant = false }
    // Une seule fois, a l'ouverture de l'ecran.
  }, [])

  /** <c>reprise</c> : la saisie revenue a reposer sur ce modele. Sans elle, ouvrir un modele oublie les changements du precedent. */
  async function ouvrir(code: string, reprise: LettreGardee | null = null) {
    setEnAttente(null)
    setOuverture(code)
    setMessage(null)
    try {
      const [r] = await Promise.all([appeler<{ message: string | null; modele: Modele | null }>('EcranModelesCourriers.Modele', code, null), preparerPolices()])
      if (!r.modele) { setMessage(r.message ?? 'Ce modèle n’a pas pu être ouvert.'); return }
      const ancienne = reprise && reprise.version !== r.modele.version
        ? (await appeler<{ modele: Modele | null }>('EcranModelesCourriers.Modele', code, reprise.version)).modele : null
      if (reprise && reprise.version !== r.modele.version && !ancienne) {
        setMessage(`Vos changements portaient sur la version ${reprise.version}, qui ne se relit plus : la lettre est celle de la version ${r.modele.version}.`)
      }
      aReprendre.current = reprise && (reprise.version === r.modele.version || ancienne) ? { gardee: reprise, ancienne: ancienne?.corps ?? null } : null
      if (!reprise) setGardee(null)
      remise.current = null
      setLettre(null)
      setCommuns(new Map())
      setEcarts(null)
      setEssais(null)
      setConfirmer(false)
      setFinale(false)
      setTrouves([])
      setAutre('')
      // A l'ouverture de l'ecran (liste pas encore lue), le courrier neuf que l'agent nommait revient avec lui.
      if (vue) setCreation(null)
      setRetrait(false)
      const { dossiers } = r.modele
      setDossier((avant) => (reprise && dossiers.some((d) => d.cle === avant) ? avant : dossiers[0]?.cle ?? null))
      setModele(r.modele)
      void appeler<{ paragraphe: number; modeles: number }[]>('EcranModelesCourriers.Passages', code)
        .then((p) => setCommuns(new Map((p ?? []).map((x) => [x.paragraphe, x.modeles]))))
        .catch(() => undefined)
    } catch (e) {
      setMessage(`Ce modèle n’a pas pu être ouvert (${e instanceof Error ? e.message : String(e)}).`)
    } finally {
      setOuverture(null)
    }
  }

  const choisirModele = (code: string) => {
    if (code === modele?.code) return
    if (ecarts || gardee) setEnAttente(code)
    else void ouvrir(code)
  }

  // ------------------------------------------------------------------ l'editeur

  /** Relit l'etat de l'editeur apres un changement : tout de suite ce que les boutons montrent, un instant plus tard ce qui a change. */
  const relire = useCallback(() => {
    const e = editeur.current
    if (!e) return
    setPages(e.pages)
    setGestes({ annuler: e.peutAnnuler, retablir: e.peutRetablir })
    setEssaiPerime(true)
    window.clearTimeout(suite.current)
    suite.current = window.setTimeout(() => {
      const c = e.changements()
      const rien = c.modifies.length === 0 && c.retires.length === 0 && c.ajoutes === 0
      setEcarts(rien ? null : c)
      garderVif.current(rien ? null : e)
      e.marquer(vif.current.communs, c.modifies)
    }, 150)
  }, [])

  /** Range ce que l'agent a change (null : plus rien). */
  const garder = (e: Editeur | null) => {
    if (!modele) return
    if (!e) { setGardee(null); return }
    const corps = e.corps()
    setGardee({
      code: modele.code, version: modele.version, morceaux: depart.current.length, changements: comparer(depart.current, couper(corps)), rangs: e.rangs(),
      ...(remise.current?.corps === corps ? { remise: remise.current.numero } : {}),
    })
  }
  const garderVif = useRef(garder)
  garderVif.current = garder

  /** Repose la saisie revenue sur le modele que l'editeur vient d'ouvrir ; rend ce que l'agent doit savoir, et false si elle n'a
   *  pas pu l'etre : elle reste alors gardee, tant que l'agent ne change rien. */
  const reprendre = (e: Editeur, m: Modele, { gardee: g, ancienne }: { gardee: LettreGardee; ancienne: string | null }): [posee: boolean, dit: string | null] => {
    const images = table(m.images)
    const actuel = depart.current
    let base = actuel
    if (ancienne !== null) {
      // Le texte d'alors, ecrit par le meme chemin que celui d'aujourd'hui : les deux se comparent.
      e.ouvrir(ancienne, images, m.peutModifier)
      base = couper(e.corps())
      e.ouvrir(m.corps, images, m.peutModifier)
    }
    if (base.length !== g.morceaux) {
      return [false, 'Vos changements n’ont pas pu être reposés sur cette lettre : elle est montrée telle qu’elle est enregistrée.']
    }
    const mien = appliquer(base, g.changements).join('')
    if (ancienne === null) {
      e.ouvrir(mien, images, m.peutModifier, true, g.rangs)
      if (g.remise !== undefined) remise.current = { numero: g.remise, corps: e.corps() }
      return [true, null]
    }
    const { changements, croises } = reunir(g.changements, comparer(base, actuel))
    const reuni = appliquer(base, changements).join('')
    const lu = lireModele(reuni)
    if (!reperesEntiers(lu.corps, lu.jetons)) {
      e.ouvrir(mien, images, m.peutModifier, true)
      return [true, `La version ${m.version} a été enregistrée entre-temps et ne se réunit pas à vos changements : la lettre montre VOTRE texte, sans elle. `
        + 'Comparez dans « Versions » avant d’enregistrer.']
    }
    e.ouvrir(reuni, images, m.peutModifier, true)
    return [true, `La version ${m.version} a été enregistrée entre-temps : vos changements y sont reposés.`
      + (croises ? ' Elle change aussi un passage que vous aviez changé : votre texte y est gardé, comparez avant d’enregistrer.' : '')]
  }
  const reprendreVif = useRef(reprendre)
  reprendreVif.current = reprendre

  useLayoutEffect(() => {
    const h = hote.current
    if (!h || !modele) return
    const e = new Editeur(h, modele.styles, {
      change: relire,
      menu: (m) => { vif.current.filtre = m?.filtre ?? ''; choisir(0); setMenu(m) },
      toucheMenu: (t) => toucheMenu(t),
      dire: setMessage,
      style: setStyle,
    })
    editeur.current = e
    e.ouvrir(modele.corps, table(modele.images), modele.peutModifier)
    depart.current = couper(e.corps())
    setPages(e.pages)
    setGestes({ annuler: false, retablir: false })
    const revenue = aReprendre.current
    aReprendre.current = null
    if (revenue) {
      const [posee, dit] = reprendreVif.current(e, modele, revenue)
      if (dit) setMessage(dit)
      if (posee) relire()
    }
    return () => {
      e.detruire()
      editeur.current = null
      window.clearTimeout(suite.current)
    }
  }, [modele, relire])

  /** Le texte en cours, rempli par le serveur avec ces dossiers (aucun : la lettre nue). */
  const remplir = useCallback(async (code: string, dossiers: string[]): Promise<Lettre[] | null> => {
    const e = editeur.current
    if (!e) return null
    const r = await appeler<{ message: string | null; lettres: Lettre[] }>('EcranModelesCourriers.Remplir', code, e.corpsARemplir() + Sondes, dossiers)
    if (r.message) { setMessage(r.message); return null }
    return r.lettres
  }, [])

  /** Remplit la feuille avec le dossier choisi. */
  const rafraichir = useCallback(async (m: Modele, cle: string | null): Promise<Lettre | null> => {
    const tour = ++demande.current
    try {
      const l = (await remplir(m.code, cle === null ? [] : [cle]))?.[0]
      if (!l || tour !== demande.current || !editeur.current) return null
      if (l.motif) { setMessage(l.motif); return null }
      editeur.current.remplir({ corps: sansSondes(l.corps).corps, entete: l.entete, images: table(l.images) }, cle === null)
      setPages(editeur.current.pages)
      setFois(editeur.current.repetitions())
      setLettre(l)
      return l
    } catch {
      setMessage('Le serveur n’a pas pu remplir la lettre avec ce dossier.')
      return null
    }
  }, [remplir])

  useEffect(() => { if (modele) void rafraichir(modele, dossier) }, [modele, dossier, rafraichir])

  useEffect(() => {
    editeur.current?.marquer(communs, editeur.current.changements().modifies)
  }, [communs, lettre])

  useEffect(() => {
    editeur.current?.reperes(repere)
    if (editeur.current) setPages(editeur.current.pages)
  }, [repere, modele])

  // La feuille a la taille du papier (1 pt = 4/3 px), reduite seulement si la colonne est plus etroite : la reduction ne change que le dessin, pas la mise en
  // page (les lignes coupent aux memes mots).
  const geo = editeur.current?.geometrie
  const largeur = ((geo?.largeur ?? 595.3) * 96) / 72
  const hauteur = ((geo?.hauteur ?? 841.9) * 96) / 72
  useLayoutEffect(() => {
    const el = defile.current
    if (!el || typeof ResizeObserver === 'undefined') return
    const ajuster = () => {
      const { paddingLeft, paddingRight } = getComputedStyle(el), place = el.clientWidth - (parseFloat(paddingLeft) || 0) - (parseFloat(paddingRight) || 0) - 24
      if (place > 0) setEchelle(Math.min(1, Math.floor((place / largeur) * 100) / 100))
    }
    ajuster()
    const suivi = new ResizeObserver(ajuster)
    suivi.observe(el)
    return () => suivi.disconnect()
  }, [largeur, modele])

  // ------------------------------------------------------------------ les champs

  const champs = useMemo<ChampAPoser[]>(() => {
    const valeurs = lettre ? sansSondes(lettre.corps).valeurs : []
    return [
      ...(lettre?.champs ?? []).map((c) => ({
        cle: `${c.etape}|${c.operation}|${c.ult}`, libelle: c.ult.replace(/^'|'$/g, ''), valeur: c.valeur.replace(/\|/g, ' '), groupe: 'Dossier' as const,
        donnee: { etape: c.etape, operation: c.operation, ult: c.ult },
      })),
      ...BalisesDuGreffe.map((b, i) => ({ cle: b.brut, libelle: b.libelle, valeur: valeurs[i] ?? '', groupe: 'Greffe' as const, brut: b.brut })),
      ...(modele?.fusion ?? []).map((f) => ({ cle: `%%${f.nom}%%`, libelle: f.nom, valeur: '', groupe: 'Images' as const, brut: `%%${f.nom}%%`, image: f.donnees })),
    ]
  }, [lettre, modele])

  const proposes = useMemo(() => (menu ? filtrer(champs, menu.filtre) : []), [menu, champs])
  vif.current.champs = champs
  vif.current.communs = communs

  const poser = (c: ChampAPoser) => {
    if (!editeur.current?.poserChamp(c) || !modele) return
    setMessage(null)
    // Le serveur dit la vraie valeur (une date de generation, une adresse sur plusieurs lignes, un passage qui sort plusieurs fois).
    void rafraichir(modele, dossier)
  }

  function choisir(i: number) {
    vif.current.choix = i
    setChoix(i)
  }

  function toucheMenu(t: string): boolean {
    const liste = filtrer(vif.current.champs, vif.current.filtre)
    const i = vif.current.choix
    if (t === 'ArrowDown' || t === 'ArrowUp') {
      if (liste.length > 0) choisir((i + (t === 'ArrowDown' ? 1 : liste.length - 1)) % liste.length)
      return true
    }
    if (t === 'Enter' || t === 'Tab') {
      const c = liste[i]
      if (c) poserVif.current(c)
      else editeur.current?.fermerMenu()
      return true
    }
    return false
  }
  const poserVif = useRef(poser)
  poserVif.current = poser

  // ------------------------------------------------------------------ enregistrer, versions

  const passagesChanges = useMemo(() => (ecarts?.modifies ?? []).filter((r) => communs.has(r)), [ecarts, communs])
  const autresModeles = Math.max(0, ...passagesChanges.map((r) => communs.get(r) ?? 0))

  const resumeDe = (c: Changements) => (remise.current && remise.current.corps === editeur.current?.corps() ? `version ${remise.current.numero} rétablie` : resume(c))

  const enregistrer = async () => {
    const e = editeur.current
    if (!e || !modele || !ecarts) return
    setOccupe(true)
    try {
      const aussi = partout === true ? passagesChanges.map((p) => ({ paragraphe: p, html: e.paragraphe(p) })).filter((p) => p.html !== null) : []
      const r = await appeler<Resultat>('EcranModelesCourriers.Enregistrer',
        { code: modele.code, base: modele.derniere, corps: e.corps(), resume: resumeDe(ecarts), communs: aussi })
      if (r.ok) {
        const garde = { dossier, trouves }
        setGardee(null)
        finDeSaisie()
        await ouvrir(modele.code)
        setTrouves(garde.trouves)
        setDossier(garde.dossier)
        setVue((v) => (v ? { ...v, modeles: v.modeles.map((m) => (m.code === modele.code ? { ...m, version: r.version?.numero ?? m.version } : m)) } : v))
      }
      setMessage(r.message)
    } catch {
      setMessage('Rien n’est enregistré : le serveur n’a pas répondu.')
    } finally {
      setOccupe(false)
      setConfirmer(false)
      setPartout(null)
    }
  }

  const retablir = async (v: Version) => {
    if (!modele) return
    const r = await appeler<{ message: string | null; modele: Modele | null }>('EcranModelesCourriers.Modele', modele.code, v.numero)
    if (!r.modele || !editeur.current) { setMessage(r.message ?? 'Cette version n’a pas pu être lue.'); return }
    editeur.current.ouvrir(r.modele.corps, table(r.modele.images), modele.peutModifier, true)
    remise.current = { numero: v.numero, corps: editeur.current.corps() }
    relire()
    void rafraichir(modele, dossier)
    setMessage(`La version ${v.numero} est dans la lettre : enregistrez pour la garder.`)
  }

  const toutAnnuler = () => {
    if (!modele || !editeur.current) return
    editeur.current.ouvrir(modele.corps, table(modele.images), modele.peutModifier)
    setEcarts(null)
    setGardee(null)
    setConfirmer(false)
    relire()
    void rafraichir(modele, dossier)
    setMessage('Changements annulés.')
  }

  // ------------------------------------------------------------------ creer, retirer, choisir un dossier

  /** Relit la liste : le courrier cree (ou retire) y prend sa place. */
  const relireListe = async () => {
    const v = await appeler<Vue>('EcranModelesCourriers.Ouvrir')
    if (v.mode === 'serveur') setVue(v)
  }

  const creer = async () => {
    if (!creation?.entite) return
    setOccupe(true)
    try {
      const r = await appeler<{ ok: boolean; message: string; code: string | null }>('EcranModelesCourriers.Creer', {
        libelle: creation.nom.trim(), entite: creation.entite, depuis: creation.depart === 'copie' ? modele?.code ?? null : null, enTete: creation.depart === 'entete' })
      if (r.ok && r.code) {
        await Promise.all([ouvrir(r.code), relireListe()])
        setRecherche('')
      }
      setMessage(r.message)
    } catch {
      setMessage('Aucun courrier n’est créé : le serveur n’a pas répondu.')
    } finally { setOccupe(false) }
  }

  const retirer = async (retire: boolean) => {
    if (!modele) return
    setOccupe(true)
    try {
      const r = await appeler<{ ok: boolean; message: string }>('EcranModelesCourriers.Retirer', modele.code, retire)
      if (r.ok) {
        setModele({ ...modele, retire })
        await relireListe()
      }
      setMessage(r.message)
    } catch {
      setMessage('Rien n’est changé : le serveur n’a pas répondu.')
    } finally {
      setOccupe(false)
      setRetrait(false)
    }
  }

  /** Remplit le courrier avec un dossier du greffe, cherche par son numero ou son nom : le premier trouve, les autres a la suite dans la liste. */
  const chercherDossier = async () => {
    if (!modele || autre.trim() === '') return
    const r = await appeler<Dossier[] | null>('EcranModelesCourriers.Dossiers', modele.code, autre.trim()).catch(() => null)
    if (!r) { setMessage('Le serveur n’a pas pu chercher ce dossier.'); return }
    if (r.length === 0) { setMessage(`Aucun dossier ne porte « ${autre.trim()} ».`); return }
    setTrouves(r)
    setDossier(r[0]!.cle)
    setMessage(r.length === 1 ? null : `${r.length} dossiers correspondent : la lettre montre le premier, les autres sont dans la liste.`)
  }

  // ------------------------------------------------------------------ l'essai

  const dossiers = useMemo<readonly Dossier[]>(() => {
    const vus = new Set(trouves.map((d) => d.cle))
    return [...trouves, ...(modele?.dossiers ?? []).filter((d) => !vus.has(d.cle))].slice(0, 30)
  }, [modele, trouves])

  const essayer = async () => {
    const e = editeur.current
    const racine = hoteEssai.current
    if (!e || !modele || !racine || dossiers.length === 0) return
    setOccupe(true)
    try {
      const essayes = dossiers.slice(0, 10)
      const ids = essayes.map((d) => d.cle)
      const lettres = await remplir(modele.code, ids)
      const avant = ecarts ? (await appeler<{ lettres: Lettre[] }>('EcranModelesCourriers.Remplir', modele.code, null, ids)).lettres : null
      if (!lettres) return
      const noms = e.nomsDesChamps()
      const mettre = (l: Lettre): Feuille => {
        const h = document.createElement('div')
        racine.append(h)
        return dessinerLettre(h, modele.styles, sansSondes(l.corps).corps, l.entete, new Map([...table(modele.images), ...table(l.images)]))
      }
      const bilan = essayes.map((d): Essai => {
        const l = lettres.find((x) => x.dossier === d.cle)
        if (!l || l.motif) return { dossier: d, pages: 0, problemes: [l?.motif ?? 'Ce dossier n’a pas été rempli.'] }
        const f = mettre(l)
        const vides = new Set<string>()
        f.corps.querySelectorAll('[data-rv-i]').forEach((x) => {
          if ((x.textContent ?? '').trim().length === 0 && !x.querySelector('img')) vides.add(noms.get(Number(x.getAttribute('data-rv-i'))) ?? 'un champ')
        })
        const problemes = [...vides].map((v) => `« ${v} » est vide dans ce dossier`)
        if (zonesTropPleines(f) > 0) problemes.push('Un cadre de l’en-tête (adresse, références) est trop petit pour ce dossier')
        const base = avant?.find((x) => x.dossier === d.cle && !x.motif)
        const pagesAvant = base ? mettre(base).pages : f.pages
        if (f.pages > pagesAvant) problemes.push(`La lettre passe de ${pluriel(pagesAvant, 'page')} à ${f.pages}`)
        return { dossier: d, pages: f.pages, problemes }
      })
      setEssais(bilan)
      setEssaiPerime(false)
    } catch {
      setMessage('L’essai n’a pas pu être fait : le serveur n’a pas répondu.')
    } finally {
      racine.replaceChildren()
      setOccupe(false)
    }
  }
  const aRevoir = (essais ?? []).filter((r) => r.problemes.length > 0).length

  // ------------------------------------------------------------------ la lettre finale, l'impression

  /** Dessine la lettre telle qu'elle s'imprime, avec le texte et le dossier du moment. */
  const dessinerFinale = async (dans: HTMLElement | null): Promise<Feuille | null> => {
    if (!modele || dossier === null || !dans) return null
    const l = await rafraichir(modele, dossier)
    return l ? dessinerLettre(dans, modele.styles, sansSondes(l.corps).corps, l.entete, new Map([...table(modele.images), ...table(l.images)])) : null
  }

  useEffect(() => {
    if (!finale) return
    void dessinerFinale(hoteFinale.current).then((f) => { if (f) setPages(f.pages) })
    // Redessinee a chaque dossier choisi ; le texte ne change pas tant qu'elle est montree.
  }, [finale, dossier, modele])

  const imprimer = async () => {
    setOccupe(true)
    try {
      if (!await dessinerFinale(hoteImpression.current)) return
      document.body.classList.add('rig-mc-imprime')
      const fin = () => {
        document.body.classList.remove('rig-mc-imprime')
        window.removeEventListener('afterprint', fin)
      }
      window.addEventListener('afterprint', fin)
      window.print()
    } finally { setOccupe(false) }
  }

  const apercuPdf = async () => {
    setOccupe(true)
    try {
      if (!await dessinerFinale(hoteImpression.current) || !modele) return
      document.body.classList.add('rig-mc-imprime')
      const chemin = await appeler<string | null>('EcranModelesCourriers.Pdf', `${modele.code}-${dossier}`, true)
      if (chemin) setReflet((n) => n + 1)
      setMessage(chemin
        ? `Aperçu PDF ouvert (${chemin.split(/[\\/]/).pop()}) : la feuille imprimée, fabriquée par le même moteur que l’écran.`
        : 'L’aperçu PDF n’a pas pu être fabriqué.')
    } catch {
      setMessage('L’aperçu PDF n’a pas pu être fabriqué.')
    } finally {
      document.body.classList.remove('rig-mc-imprime')
      setOccupe(false)
    }
  }

  // ------------------------------------------------------------------ le dessin

  const filtres = useMemo(() => {
    const f = plier(recherche).split(/\s+/).filter(Boolean)
    return (vue?.modeles ?? []).filter((m) => { const t = plier(`${m.code} ${m.libelle}`); return f.every((x) => t.includes(x)) })
  }, [vue, recherche])

  const modifiable = modele?.peutModifier === true && !finale
  const boiteCadre = cadre.current?.getBoundingClientRect()
  const placeMenu = menu && boiteCadre ? {
    top: Math.max(8, Math.min(menu.haut - boiteCadre.top + 4, boiteCadre.height - 330)), left: Math.max(8, Math.min(menu.gauche - boiteCadre.left, boiteCadre.width - 340)),
  } : { top: 8, left: 8 }
  const sansPapier = dossier === null ? 'Aucun courrier de ce modèle n’a ses données dans la base : il n’y a pas de dossier avec lequel l’imprimer.' : undefined
  const forme = (c: 'gras' | 'italique' | 'souligne' | 'puces' | 'numeros', nom: string, dessin: React.ReactNode) => (
    <button type="button" className="rig-mc-forme" aria-label={nom} title={nom} aria-pressed={style[c]} disabled={!modifiable}
            onMouseDown={(e) => e.preventDefault()} onClick={() => editeur.current?.commande(c)}>{dessin}</button>
  )
  const modeles = vue?.modeles ?? [], ouvert = modeles.find((m) => m.code === modele?.code)
  const crees = modeles.filter((m) => m.entite), repris = modeles.filter((m) => !m.entite)
  /** Un modele choisi dans une liste : elle se referme. */
  const prendre = (code: string) => { setCherche(false); choisirModele(code) }
  const attente = !vue ? 'Lecture des modèles du greffe…' : ouverture ? `Ouverture de ${ouverture}…` : vue.message
  const dit = message ?? attente

  return (
    <div className="rig-proc__corps rig-mc" data-saisie-tenue="" style={habit.style}>
      <style>{Habit}</style>
      {/* Le fond de l'accueil, sur une seule image. Un tableau vivant ou un fond uni est deja peint derriere chaque ecran (--rig-peinture, rig-accueil.css). */}
      {!fondUniAffiche() && fondDe(theme).matiere !== 'tableau' && <div className="rig-mc-fond"><FondTheme key={theme} theme={theme} visible={visible} fige /></div>}

      <div className="rig-mc-page">
        <div className="rig-mc-recherche" onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget)) setCherche(false) }}
             onKeyDown={(e) => {
               if (e.key === 'Escape' && recherche) { e.preventDefault(); if (cherche) setCherche(false); else setRecherche('') }
               if (cherche) parcourir(e, trouvailles.current)
             }}>
          <div className="rig-mc-champ rig-panneau">
            <label>
              <svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="11" cy="11" r="7" /><path d="m20 20-4-4" /></svg>
              <input type="search" aria-label="Chercher un modèle" placeholder="Chercher un modèle (nom ou code)" value={recherche} spellCheck={false}
                     onFocus={() => setCherche(true)} onClick={() => setCherche(true)} onChange={(e) => { setRecherche(e.target.value); setCherche(true) }}
                     onKeyDown={(e) => { if (e.key === 'Enter' && recherche && filtres[0]) { e.preventDefault(); prendre(filtres[0].code) } }} />
            </label>
            {modele && (
              <div className="rig-mc-ouverte">
                <Objet nom={FAMILLES[rangFamille(modele)]!.objet} classe="rig-mc-objet" />
                <b title={modele.libelle}>{modele.libelle || modele.code}</b>
                <small>{modele.code}{ouvert && ouvert.editions > 0 ? ` · ${pluriel(ouvert.editions, 'courrier')}` : ''} · {pluriel(pages, 'page')}</small>
                {modele.entite && <span className="rig-etat" title="Les dossiers où les agents trouvent ce courrier">{genre(modele.entite)?.nom}</span>}
                {modele.retire && <span className="rig-etat rig-etat--attente" title="Les dossiers ne le proposent plus">Retiré</span>}
                {dossiers.length === 0 && <span className="rig-etat rig-etat--attente" title={sansPapier}>Sans dossier</span>}
                {!modele.peutModifier && <span className="rig-etat rig-etat--attente">Lecture seule</span>}
                {modele.entite && modele.peutModifier && (
                  <button type="button" className="rig-mc-lien" disabled={occupe}
                          title={modele.retire ? 'Le proposer de nouveau dans les dossiers' : 'Ne plus le proposer dans les dossiers ; les lettres déjà écrites restent'}
                          onClick={() => (modele.retire ? void retirer(false) : setRetrait(true))}>{modele.retire ? 'Remettre en service' : 'Retirer…'}</button>
                )}
              </div>
            )}
          </div>
          {cherche && recherche.trim() !== '' && (
            <div ref={trouvailles} className="rig-mc-volet rig-mc-trouves rig-panneau" role="group" aria-label="Modèles trouvés" tabIndex={-1}>
              <h3>« {recherche.trim()} » <i>{filtres.length}</i></h3>
              <div className="rig-mc-defile">
                {filtres.length > 0 && <ListeModeles modeles={filtres.slice(0, TROUVES_AU_PLUS)} nom="Modèles trouvés" courant={modele?.code} choisir={prendre} />}
                {filtres.length > TROUVES_AU_PLUS && <p className="rig-mc-aide rig-mc-vide">{filtres.length - TROUVES_AU_PLUS} autres modèles : précisez la recherche.</p>}
                {vue && filtres.length === 0 && <p className="rig-mc-aide rig-mc-vide">Aucun modèle ne correspond.</p>}
              </div>
            </div>
          )}
        </div>

        <div className="rig-mc-colonne">
          <Carte objet="fichier" titre="Modèles" nombre={vue ? modeles.length : undefined} aide="les plus envoyés d’abord" classe="rig-mc-modeles">
            <div className="rig-mc-defile">
              {crees.length > 0 && (
                <>
                  <p className="rig-mc-aide rig-mc-vide">Créés par le greffe</p>
                  <ul className="rig-mc-liste" aria-label="Créés par le greffe">
                    {crees.map((m) => <li key={m.code}><LigneModele modele={m} ouvert={m.code === modele?.code} choisir={prendre} /></li>)}
                  </ul>
                  <p className="rig-mc-aide rig-mc-vide">Les autres modèles</p>
                </>
              )}
              <ul className="rig-mc-liste" aria-label="Modèles les plus envoyés">
                {repris.slice(0, PLUS_ENVOYES).map((m) => <li key={m.code}><LigneModele modele={m} ouvert={m.code === modele?.code} choisir={prendre} /></li>)}
              </ul>
              {repris.length > PLUS_ENVOYES && <p className="rig-mc-aide rig-mc-vide">Les {repris.length - PLUS_ENVOYES} autres : par la recherche ou les familles du bas.</p>}
            </div>
            {modele?.peutModifier && (
              <button type="button" className="rig-mc-essayer" disabled={occupe || creation !== null} title="Depuis une page blanche, l’en-tête du greffe ou la copie de la lettre ouverte"
                      onClick={() => { setRetrait(false); setConfirmer(false); setCreation({ nom: '', depart: 'copie', entite: genreDe(modele) }) }}>Nouveau courrier…</button>
            )}
          </Carte>
          <Carte objet="versions" titre="Versions" nombre={modele?.versions.length} classe="rig-mc-versions">
            <div className="rig-mc-defile">
              {modele && (
                <ul className="rig-mc-liste" aria-label="Versions de la lettre">
                  {[...modele.versions].reverse().map((v) => (
                    <li key={v.numero} className="rig-mc-version">
                      <b>Version {v.numero}</b>
                      <span className="rig-mc-aide">{v.auteur}{v.le ? ` · ${quand(v.le)}` : ''}<br />{v.resume}</span>
                      {v.numero === modele.derniere && !ecarts
                        ? <span className="rig-etat rig-etat--ok">Dans la lettre</span>
                        : modele.peutModifier && (
                          <button type="button" className="rig-mc-lien" aria-label={`Rétablir la version ${v.numero}`} onClick={() => void retablir(v)}>Rétablir</button>
                        )}
                    </li>
                  ))}
                </ul>
              )}
            </div>
          </Carte>
        </div>

        <div className="rig-mc-outils rig-panneau" role="toolbar" aria-label="Mise en forme">
          <div className="rig-mc-formes">
            {forme('gras', 'Gras (Ctrl+B)', <b>G</b>)}
            {forme('italique', 'Italique (Ctrl+I)', <i>I</i>)}
            {forme('souligne', 'Souligné (Ctrl+U)', <u>S</u>)}
            {forme('puces', 'Liste à puces', '•')}
            {forme('numeros', 'Liste numérotée', '1.')}
            <s aria-hidden="true" />
            <button type="button" className="rig-mc-forme" aria-label="Annuler (Ctrl+Z)" title="Annuler (Ctrl+Z)" disabled={!modifiable || !gestes.annuler}
                    onMouseDown={(e) => e.preventDefault()} onClick={() => editeur.current?.annuler()}>↶</button>
            <button type="button" className="rig-mc-forme" aria-label="Refaire (Ctrl+Y)" title="Refaire (Ctrl+Y)" disabled={!modifiable || !gestes.retablir}
                    onMouseDown={(e) => e.preventDefault()} onClick={() => editeur.current?.retablir()}>↷</button>
          </div>
          <div className="rig-mc-actions">
            <Geste objet="champ" disabled={!modifiable} title="Insérer un champ au curseur (ou tapez « { »)"
                   onMouseDown={(e) => e.preventDefault()} onClick={() => { editeur.current?.redonnerLaMain(); editeur.current?.ouvrirMenu() }}>+ Champ</Geste>
            <Geste objet="reperes" aria-pressed={repere} disabled={!modele || finale}
                   title="Montre à l’écran les champs, les passages communs, les paragraphes modifiés et ce que ce dossier ne remplit pas ; rien ne s’imprime"
                   onClick={() => setRepere((r) => !r)}>Afficher les repères</Geste>
            <Geste objet="finale" aria-pressed={finale} disabled={!modele || dossier === null} title={sansPapier ?? 'La lettre telle qu’elle sort de l’imprimante'}
                   onClick={() => { if (!finale) setReflet((n) => n + 1); setFinale(!finale) }}>Lettre finale</Geste>
          </div>
        </div>

        <section ref={cadre} className="rig-mc-lettre" aria-label="La lettre">
          <div className="rig-mc-dialogues">
            {enAttente && (
              <div className="rig-mc-dialogue rig-panneau" role="dialog" aria-label="Changements non enregistrés">
                <div>Ce courrier a des changements non enregistrés. Ouvrir <b>{enAttente}</b> les perd.</div>
                <div className="rig-zone__actions">
                  <button type="button" className="rig-bouton rig-bouton--fort" onClick={() => setEnAttente(null)}>Rester sur ce courrier</button>
                  <button type="button" className="rig-bouton" onClick={() => void ouvrir(enAttente)}>Perdre les changements</button>
                </div>
              </div>
            )}

            {retrait && modele && (
              <div className="rig-mc-dialogue rig-panneau" role="dialog" aria-label="Retirer ce courrier">
                <div>Les agents ne trouveront plus <b>{modele.libelle}</b> dans {genre(modele.entite)?.pluriel}. Les lettres déjà écrites restent, et vous pourrez le remettre.</div>
                <div className="rig-zone__actions">
                  <button type="button" className="rig-bouton rig-bouton--fort" disabled={occupe} onClick={() => void retirer(true)}>Retirer</button>
                  <button type="button" className="rig-bouton" onClick={() => setRetrait(false)}>Le garder</button>
                </div>
              </div>
            )}

            {creation && (
              <form className="rig-mc-dialogue rig-panneau" role="dialog" aria-label="Nouveau courrier" onSubmit={(e) => { e.preventDefault(); void creer() }}>
                <MosaiqueDe groupes={[
                { titre: 'Nom du courrier', champs: 1, liste: true, contenu: <label>
                  Celui que les agents verront dans leurs dossiers<br />
                  <input type="text" aria-label="Nom du courrier" className="rig-saisie-champ__saisie" autoFocus maxLength={100} value={creation.nom} onChange={(e) => setCreation({ ...creation, nom: e.target.value })} />
                </label> },
                { titre: 'Partir de', sujet: 'Modèle', champs: 1, liste: true, contenu: <fieldset aria-label="Partir de">
                  {modele && (
                    <label><input type="radio" name="depart" checked={creation.depart === 'copie'} onChange={() => setCreation({ ...creation, depart: 'copie', entite: creation.entite ?? genreDe(modele) })} />
                      {' '}La copie de « {modele.libelle} », la lettre ouverte{ecarts ? ' (sans vos changements non enregistrés)' : ''}</label>
                  )}
                  <label><input type="radio" name="depart" checked={creation.depart === 'entete'} onChange={() => setCreation({ ...creation, depart: 'entete' })} />
                    {' '}Une page à l’en-tête du greffe, avec l’adresse du destinataire et la date</label>
                  <label><input type="radio" name="depart" checked={creation.depart === 'blanche'} onChange={() => setCreation({ ...creation, depart: 'blanche' })} /> Une page blanche</label>
                </fieldset> },
                { titre: 'Pour quels dossiers ?', sujet: 'Dossiers', champs: 1, liste: true, contenu: <fieldset aria-label="Pour quels dossiers ?">
                  <div>Les agents l’y trouveront, et ses champs s’y rempliront.</div>
                  {Genres.map((g) => (
                    <label key={g.entite}><input type="radio" name="genre" checked={creation.entite === g.entite} onChange={() => setCreation({ ...creation, entite: g.entite })} />
                      {' '}{g.pluriel[0]!.toUpperCase() + g.pluriel.slice(1)}</label>
                  ))}
                </fieldset> },
                ]} />
                <div className="rig-zone__actions">
                  <button type="submit" className="rig-bouton rig-bouton--fort" disabled={occupe || creation.nom.trim() === '' || !creation.entite}>Créer le courrier</button>
                  <button type="button" className="rig-bouton" onClick={() => setCreation(null)}>Annuler</button>
                </div>
              </form>
            )}

            {confirmer && ecarts && modele && (
              <div className="rig-mc-dialogue rig-panneau" role="dialog" aria-label="Enregistrer une version">
                <div><b>Version {modele.derniere + 1}</b> : {resumeDe(ecarts)}.</div>
                {passagesChanges.length > 0 && (
                  <fieldset>
                    <legend>
                      {passagesChanges.length > 1 ? `${passagesChanges.length} des passages changés sont aussi dans d’autres modèles` : 'Le passage changé est aussi dans d’autres modèles'}
                      {' '}(<b>{pluriel(autresModeles, 'modèle')}</b>{passagesChanges.length > 1 ? ' pour le plus répandu' : ''}). Le changer où ?
                    </legend>
                    <label>
                      <input type="radio" name="passage-commun" checked={partout === false} onChange={() => setPartout(false)} /> Dans ce courrier seulement
                    </label>
                    <label>
                      <input type="radio" name="passage-commun" checked={partout === true} onChange={() => setPartout(true)} /> Dans ce courrier et dans tous les
                      autres modèles qui l’utilisent (chacun reçoit sa propre version, qui peut être rétablie)
                    </label>
                  </fieldset>
                )}
                {essais && !essaiPerime && aRevoir > 0 && <div>L’essai trouve <b>{pluriel(aRevoir, 'dossier')} à revoir</b> sur {essais.length}.</div>}
                {(!essais || essaiPerime) && dossiers.length > 0 && (
                  <div>Ce texte n’a pas été essayé sur de vrais dossiers.{' '}
                    <button type="button" className="rig-mc-lien" disabled={occupe} onClick={() => void essayer()}>L’essayer</button></div>
                )}
                <div className="rig-zone__actions">
                  <button type="button" className="rig-bouton rig-bouton--fort" disabled={occupe || (passagesChanges.length > 0 && partout === null)}
                          onClick={() => void enregistrer()}>Enregistrer la version {modele.derniere + 1}</button>
                  <button type="button" className="rig-bouton" onClick={() => setConfirmer(false)}>Continuer à modifier</button>
                  <button type="button" className="rig-bouton" onClick={toutAnnuler}>Abandonner les changements</button>
                </div>
              </div>
            )}
          </div>

          <div ref={defile} className="rig-mc-defile" onScroll={() => editeur.current?.fermerMenu()}>
            <div className="rig-mc-scene" hidden={!modele}>
              <div key={modele?.code ?? 'vide'} className="rig-mc-echelle" style={{ width: largeur * echelle, height: hauteur * pages * echelle }}>
                <div ref={hote} key={modele ? `${modele.code}#${modele.version}` : 'vide'} className="rig-mc-hote" data-testid="feuille"
                     style={{ transform: `scale(${echelle})`, display: finale ? 'none' : 'block' }} />
                <div ref={hoteFinale} className="rig-mc-hote" data-testid="lettre-finale" aria-label="Lettre finale"
                     style={{ transform: `scale(${echelle})`, display: finale ? 'block' : 'none' }} />
                {reflet > 0 && <span key={reflet} className="rig-mc-reflet" aria-hidden="true" />}
              </div>
            </div>
          </div>

          {dit && (
            <div className="rig-mc-dit">
              <span role="status">{dit}</span>
              {message && <button type="button" aria-label="Fermer ce message" title="Fermer" onClick={() => setMessage(null)}>✕</button>}
            </div>
          )}

          {menu && (
            <div className="rig-mc-menu" role="listbox" aria-label="Champs à insérer" style={placeMenu}>
              <div className="rig-mc-menu__filtre">{menu.filtre ? `Filtre : « ${menu.filtre} »` : 'Tapez pour filtrer (nom ou valeur), Entrée pour insérer'}</div>
              {proposes.map((c, i) => (
                <div key={c.cle}>
                  {proposes[i - 1]?.groupe !== c.groupe && (
                    <div className="rig-mc-menu__groupe">{c.groupe === 'Dossier' ? 'Données du dossier' : c.groupe === 'Greffe' ? 'Greffe et destinataire' : 'Images du greffe'}</div>
                  )}
                  <button type="button" role="option" aria-selected={i === choix} title={c.donnee ? `${c.donnee.operation} · ${c.donnee.etape}` : c.brut}
                          ref={i === choix ? (e) => e?.scrollIntoView?.({ block: 'nearest' }) : undefined}
                          onMouseDown={(e) => e.preventDefault()} onClick={() => poser(c)}>
                    <span>{c.libelle}</span>{c.image ? <img src={c.image} alt="" /> : <small>{c.valeur || 'vide'}</small>}
                  </button>
                </div>
              ))}
              {proposes.length === 0 && <div className="rig-mc-menu__filtre">Aucun champ ne correspond.</div>}
            </div>
          )}
        </section>

        <div className="rig-mc-colonne rig-mc-colonne--droite">
          <Carte objet="essai" titre="Essai" nombre={modele ? dossiers.length : undefined}
                 aide={dossiers.length > 0 ? (modele?.entite ? 'les derniers vrais dossiers' : 'les derniers vrais courriers') : undefined} classe="rig-mc-essai">
            {essais && (
              <p className="rig-mc-bilan">
                <span><b>{essais.length - aRevoir}</b> correcte{essais.length - aRevoir > 1 ? 's' : ''}</span>{' '}
                <span className={aRevoir > 0 ? 'rig-mc-bilan--revoir' : ''}><b>{aRevoir}</b> à revoir</span>
              </p>
            )}
            {essais && essaiPerime && ecarts && <p className="rig-mc-aide rig-mc-vide">La lettre a changé depuis cet essai.</p>}
            {modele?.entite && (
              <input type="search" className="rig-saisie-champ__saisie" aria-label="Chercher un dossier" placeholder="Autre dossier : numéro ou nom, Entrée" value={autre}
                     onChange={(e) => setAutre(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); void chercherDossier() } }} />
            )}
            <div className="rig-mc-defile">
              {modele && dossiers.length > 0 && (
                <ul className="rig-mc-liste" aria-label="Dossiers de la lettre">
                  {dossiers.map((d) => {
                    const r = essais?.find((x) => x.dossier.cle === d.cle)
                    return (
                      <li key={d.cle}>
                        <button type="button" className="rig-mc-ligne" aria-current={d.cle === dossier} title="Remplir la lettre avec ce dossier" onClick={() => setDossier(d.cle)}>
                          <span className="rig-mc-ligne__tete">
                            <b>{d.libelle}</b>
                            {r && <span className={`rig-etat ${r.problemes.length > 0 ? 'rig-etat--alerte' : 'rig-etat--ok'}`}>{r.problemes.length > 0 ? 'À revoir' : 'Correcte'}</span>}
                          </span>
                          <span className="rig-mc-aide">{[d.demande, d.le ? jour(d.le) : '', r && r.pages > 0 ? pluriel(r.pages, 'page') : ''].filter(Boolean).join(' · ')}</span>
                          {r?.problemes.map((pb) => <span key={pb} className="rig-mc-probleme">{pb}</span>)}
                        </button>
                      </li>
                    )
                  })}
                </ul>
              )}
              {modele && dossiers.length === 0 && (
                <p className="rig-mc-aide rig-mc-vide">Aucun courrier de ce modèle n’a ses données dans la base : il n’y a pas de dossier pour l’essayer.</p>
              )}
              {!finale && fois > 1 && (
                <p className="rig-mc-aide rig-mc-vide">Un passage sort {fois} fois avec ce dossier : ici vous en écrivez le modèle une fois, « Lettre finale » les montre toutes.</p>
              )}
            </div>
            {modele && dossiers.length > 0 && (
              <button type="button" className="rig-mc-essayer" disabled={occupe} onClick={() => void essayer()}
                      title="Remplit la lettre en cours avec chacun de ces dossiers : un champ vide, un cadre d’adresse trop petit ou une page de plus ressortent">
                {essais ? 'Essayer de nouveau' : `Essayer sur ${pluriel(Math.min(10, dossiers.length), 'vrai')} ${modele.entite ? 'dossier' : 'courrier'}${dossiers.length > 1 ? 's' : ''}`}
              </button>
            )}
          </Carte>
          <div className="rig-mc-carte rig-mc-gestes rig-panneau" role="group" aria-label="La lettre : PDF, impression, enregistrement">
            <Geste objet="pdf" disabled={occupe || !modele || dossier === null} title={sansPapier} onClick={() => void apercuPdf()}>Aperçu PDF</Geste>
            <Geste objet="imprimante" disabled={occupe || !modele || dossier === null} title={sansPapier} onClick={() => void imprimer()}>Imprimer…</Geste>
            <Geste objet="enregistrer" className={'rig-mc-geste' + (ecarts ? ' rig-mc-geste--pret' : '')} disabled={!ecarts || occupe || finale}
                   title={ecarts ? resumeDe(ecarts) : 'Rien n’a changé dans la lettre'} onClick={() => { setPartout(null); setConfirmer(true) }}>Enregistrer…</Geste>
          </div>
        </div>

        <BarreFamilles modeles={modeles} courant={ouvert} choisir={prendre} />
      </div>

      {/* L'essai se met en page hors de la vue ; la feuille a imprimer aussi, hors de l'application (voir habit.ts). */}
      <div ref={hoteEssai} className="rig-mc-hors-vue" aria-hidden="true" />
      {createPortal(<div className="rig-mc-impression rig-mc-hors-vue" aria-hidden="true"><div ref={hoteImpression} /></div>, document.body)}
    </div>
  )
}

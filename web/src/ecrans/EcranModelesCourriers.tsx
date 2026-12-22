// Ecran PROC_MODELES_COURRIERS « Modèles de courriers » : ecran NEUF de la V3 (conv-3050, 21/12/2026 ; branche sur les modeles du greffe, conv-3072,
// 22/12/2026). Sans origine RIG v2 a recopier : RIG v2 faisait modifier le texte d'une maquette dans Word, ce que les greffes ne veulent plus.
//
// L'ECRAN EST LA FEUILLE IMPRIMEE (demande du 21/12/2026 : « ce que j'ai a l'ecran doit ressembler exactement a ce qui va sortir de l'imprimante ») :
// l'agent ecrit sur la page du vrai modele, remplie avec un vrai dossier. L'ecran, l'essai et l'impression passent par la meme mise en page
// (modelesCourriers/page.ts) et le meme moteur (la page elle-meme, Pont/EcranModelesCourriers.cs), jamais par Word.
//
// Qui fait quoi : modele.ts lit et reecrit le texte du modele sans le traduire ; page.ts le met en page ; editeur.ts porte les gestes (ecrire, gras, listes,
// champs, annuler) ; le serveur (Serveur/Socle/Editions/ModelesCourriers.cs) remplit la lettre avec les donnees du dossier, compte les passages communs et
// garde les versions. Ici : les boutons, les panneaux, les appels.
//
//  - un CHAMP est une pastille qu'on ne casse pas en tapant ; elle montre la valeur du dossier, comme sur le papier. « { » ouvre la liste ;
//  - un PASSAGE COMMUN (un paragraphe que d'autres modeles portent aussi) modifie se change, au choix de l'agent, dans ce courrier ou dans tous ;
//  - l'ESSAI remplit la lettre avec les derniers vrais courriers du modele et dit ce qui cloche (champ vide, adresse trop longue, page de plus) ;
//  - chaque enregistrement est une VERSION, qu'on retablit.
//
// LE PROGRAMME ROUVERT (plan-faba250a, lot 6, 22/12/2026) : la lettre en cours revient avec ses changements. Seuls les passages changes sont gardes
// (modelesCourriers/reprise.ts), reposes sur la derniere version du modele : ce qu'un collegue y a enregistre entre-temps reste.

import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { useBrouillon, useFinDeSaisie, useRepere } from '../brouillons'
import { appeler } from '../pont'
import { Editeur, dessinerLettre, type ChampAPoser, type MenuChamps, type StyleAuCurseur } from './modelesCourriers/editeur'
import { lireModele, plier, reperesEntiers, resume, type Changements } from './modelesCourriers/modele'
import { preparerPolices, zonesTropPleines, type Feuille } from './modelesCourriers/page'
import { appliquer, comparer, couper, reunir, type LettreGardee } from './modelesCourriers/reprise'

interface ModeleResume { code: string; libelle: string; editions: number; version: number; modifieLe: string | null }
interface Version { numero: number; auteur: string; le: string | null; resume: string }
interface Image { nom: string; donnees: string }
interface Dossier { edition: number; libelle: string; demande: string; le: string }
interface Modele {
  code: string; libelle: string; styles: string; corps: string; version: number; derniere: number; versions: Version[]
  images: Image[]; fusion: Image[]; dossiers: Dossier[]; peutModifier: boolean
}
interface Lettre {
  edition: number; motif: string | null; corps: string; entete: string | null; images: Image[]
  champs: { etape: string; operation: string; ult: string; valeur: string }[]
}
interface Vue { mode: string; message: string | null; modeles: ModeleResume[] }
interface Resultat { ok: boolean; message: string; version: { numero: number; autresModeles: string[] } | null }

/** Un dossier essaye : ses pages, et ce qui cloche. */
interface Essai { dossier: Dossier; pages: number; problemes: string[] }

type Onglet = 'modeles' | 'essai' | 'versions'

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

const pluriel = (n: number, mot: string) => `${n} ${mot}${n > 1 ? 's' : ''}`
const jour = (iso: string) => new Date(iso).toLocaleDateString('fr-FR')
const quand = (iso: string) => new Date(iso).toLocaleString('fr-FR', { dateStyle: 'short', timeStyle: 'short' })
const table = (images: readonly Image[]) => new Map(images.map((i) => [i.nom.toLowerCase(), i.donnees]))
const nomDossier = (d: Dossier) => `${d.libelle} · ${d.demande ? `${d.demande} · ` : ''}${jour(d.le)}`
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

// Les formes de l'ecran autour de la feuille, dans les jetons du theme et du panneau (web/README.md, « Habit des écrans ») ; la feuille a ses propres regles
// (page.ts). L'IMPRESSION : la feuille a imprimer est hors de l'application (enfant direct de <body>, voir le portail) et ne sort que pendant une impression
// demandee ICI (classe rig-mc-imprime sur <body>) : une impression lancee par un autre ecran, cet onglet ouvert, ne sort pas ce courrier. Le reste du temps
// elle est mise en page hors de la vue : display:none empecherait de la mesurer. Sa page nommee ne change pas les pages des autres impressions.
const Css = `
.rig-proc__corps.rig-mc { grid-template-columns: minmax(0, 1fr) minmax(260px, 330px); grid-template-rows: minmax(0, 1fr); }
@media (max-width: 1000px) { .rig-proc__corps.rig-mc { grid-template-columns: minmax(0, 1fr); grid-template-rows: none; grid-auto-rows: auto; } }
.rig-mc .rig-mc-zone { position: relative; display: flex; flex-direction: column; gap: 8px; }
.rig-mc .rig-mc-defile { flex: 1 1 auto; min-height: 0; overflow: auto; }
.rig-mc .rig-mc-tete { display: flex; align-items: center; flex-wrap: wrap; gap: 6px 10px; }
.rig-mc .rig-mc-tete select { max-width: 340px; }
.rig-mc .rig-mc-aide { margin: 0; font-size: var(--rig-fs-dense); color: var(--rig-texte-2); }
.rig-mc .rig-mc-forme { min-width: 34px; padding-inline: 8px; }
.rig-mc .rig-mc-forme[aria-pressed="true"], .rig-mc .rig-mc-onglets [aria-selected="true"] { color: var(--rig-accent); box-shadow: inset 0 0 0 1.5px var(--rig-accent); }
.rig-mc .rig-mc-scene { display: flex; justify-content: center; padding: 12px 0 24px; }
.rig-mc .rig-mc-scene[hidden] { display: none; }
.rig-mc .rig-mc-echelle { flex: none; outline: 1px solid var(--rig-bord); }
.rig-mc .rig-mc-hote { transform-origin: 0 0; --rv-accent: var(--rig-accent); --rv-erreur: var(--rig-erreur); }
.rig-mc .rig-mc-menu { position: absolute; z-index: 5; width: 330px; max-height: 320px; overflow: auto; padding: 4px; border-radius: 12px;
  background: var(--rig-surface); box-shadow: 0 0 0 1px var(--rig-bord), 0 10px 24px -10px var(--rig-texte); }
.rig-mc .rig-mc-menu__filtre, .rig-mc .rig-mc-menu__groupe { padding: 4px 10px; font-size: var(--rig-fs-dense); color: var(--rig-texte-2); }
.rig-mc .rig-mc-menu__groupe { font-weight: 600; }
.rig-mc .rig-mc-menu button { display: flex; justify-content: space-between; gap: 12px; width: 100%; padding: 5px 10px; border: 0;
  border-radius: 8px; background: transparent; color: var(--rig-texte); font: inherit; text-align: left; cursor: pointer; }
.rig-mc .rig-mc-menu button[aria-selected="true"] { background: color-mix(in srgb, var(--rig-accent) 20%, transparent); }
.rig-mc .rig-mc-menu small { flex: 0 1 auto; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; color: var(--rig-texte-3); }
.rig-mc .rig-mc-menu span { flex: none; max-width: 220px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.rig-mc .rig-mc-menu img { max-height: 28px; max-width: 120px; background: #fff; }
.rig-mc .rig-mc-onglets { display: flex; flex-wrap: wrap; gap: 4px; }
.rig-mc .rig-mc-liste { display: grid; gap: 4px; margin: 0; padding: 0; list-style: none; }
.rig-mc .rig-mc-ligne { display: grid; gap: 2px; width: 100%; padding: 6px 10px; border: 0; border-radius: 10px; background: transparent;
  color: var(--rig-texte); font: inherit; text-align: left; cursor: pointer; }
.rig-mc .rig-mc-ligne:hover, .rig-mc .rig-mc-ligne[aria-current="true"] { background: color-mix(in srgb, var(--rig-texte) 7%, transparent); }
.rig-mc .rig-mc-ligne__tete { display: flex; justify-content: space-between; align-items: center; gap: 8px; }
.rig-mc .rig-mc-probleme { font-size: var(--rig-fs-dense); color: var(--rig-erreur); }
.rig-mc .rig-mc-dialogue { display: grid; gap: 8px; padding: 10px 12px; border-radius: 12px; box-shadow: inset 0 0 0 1.5px var(--rig-accent); }
.rig-mc .rig-mc-dialogue fieldset { display: grid; gap: 4px; margin: 0; padding: 0; border: 0; }
.rig-mc .rig-mc-dialogue legend { padding: 0; margin-bottom: 4px; }
.rig-mc-hors-vue { position: absolute; left: -100000px; top: 0; visibility: hidden; pointer-events: none; }
.rig-mc-impression { page: courrier; }
@page courrier { size: A4; margin: 0; }
@media print {
  .rig-mc-impression { display: none; }
  html:has(body.rig-mc-imprime), body.rig-mc-imprime { height: auto !important; overflow: visible !important; margin: 0 !important;
    padding: 0 !important; background: none !important; }
  body.rig-mc-imprime > :not(.rig-mc-impression) { display: none !important; }
  body.rig-mc-imprime > .rig-mc-impression { display: block !important; position: static; visibility: visible; }
}
`

export function EcranModelesCourriers() {
  const [vue, setVue] = useState<Vue | null>(null)
  const [recherche, setRecherche] = useRepere('recherche', '')
  const [modele, setModele] = useState<Modele | null>(null)
  const [ouverture, setOuverture] = useState<string | null>(null)
  const [enAttente, setEnAttente] = useState<string | null>(null)
  const [edition, setEdition] = useRepere<number | null>('dossier de la lettre', null)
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
  const [onglet, setOnglet] = useRepere<Onglet>('onglet', 'modeles')
  const [repere, setRepere] = useRepere('repères affichés', false)
  const [finale, setFinale] = useState(false)
  const [message, setMessage] = useState<string | null>(null)
  const [confirmer, setConfirmer] = useState(false)
  const [partout, setPartout] = useState<boolean | null>(null)
  const [occupe, setOccupe] = useState(false)
  const [essais, setEssais] = useState<Essai[] | null>(null)
  const [essaiPerime, setEssaiPerime] = useState(false)
  const [echelle, setEchelle] = useState(1)

  const cadre = useRef<HTMLElement>(null)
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
      const { dossiers } = r.modele
      setEdition((avant) => (reprise && dossiers.some((d) => d.edition === avant) ? avant : dossiers[0]?.edition ?? null))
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

  /** Le texte en cours, rempli par le serveur avec ces editions (aucune : sans dossier). */
  const remplir = useCallback(async (code: string, editions: number[]): Promise<Lettre[] | null> => {
    const e = editeur.current
    if (!e) return null
    const r = await appeler<{ message: string | null; lettres: Lettre[] }>('EcranModelesCourriers.Remplir', code, e.corpsARemplir() + Sondes, editions)
    if (r.message) { setMessage(r.message); return null }
    return r.lettres
  }, [])

  /** Remplit la feuille avec le dossier choisi. */
  const rafraichir = useCallback(async (m: Modele, ed: number | null): Promise<Lettre | null> => {
    const tour = ++demande.current
    try {
      const l = (await remplir(m.code, ed === null ? [] : [ed]))?.[0]
      if (!l || tour !== demande.current || !editeur.current) return null
      if (l.motif) { setMessage(l.motif); return null }
      editeur.current.remplir({ corps: sansSondes(l.corps).corps, entete: l.entete, images: table(l.images) }, ed === null)
      setPages(editeur.current.pages)
      setFois(editeur.current.repetitions())
      setLettre(l)
      return l
    } catch {
      setMessage('Le serveur n’a pas pu remplir la lettre avec ce dossier.')
      return null
    }
  }, [remplir])

  useEffect(() => { if (modele) void rafraichir(modele, edition) }, [modele, edition, rafraichir])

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
      const place = el.clientWidth - 32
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
    void rafraichir(modele, edition)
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
        const garde = edition
        setGardee(null)
        finDeSaisie()
        await ouvrir(modele.code)
        setEdition(garde)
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
    void rafraichir(modele, edition)
    setMessage(`La version ${v.numero} est dans la lettre : enregistrez pour la garder.`)
  }

  const toutAnnuler = () => {
    if (!modele || !editeur.current) return
    editeur.current.ouvrir(modele.corps, table(modele.images), modele.peutModifier)
    setEcarts(null)
    setGardee(null)
    setConfirmer(false)
    relire()
    void rafraichir(modele, edition)
    setMessage('Changements annulés.')
  }

  // ------------------------------------------------------------------ l'essai

  const essayer = async () => {
    const e = editeur.current
    const racine = hoteEssai.current
    if (!e || !modele || !racine || modele.dossiers.length === 0) return
    setOccupe(true)
    setOnglet('essai')
    try {
      const ids = modele.dossiers.map((d) => d.edition)
      const lettres = await remplir(modele.code, ids)
      const avant = ecarts ? (await appeler<{ lettres: Lettre[] }>('EcranModelesCourriers.Remplir', modele.code, null, ids)).lettres : null
      if (!lettres) return
      const noms = e.nomsDesChamps()
      const mettre = (l: Lettre): Feuille => {
        const h = document.createElement('div')
        racine.append(h)
        return dessinerLettre(h, modele.styles, sansSondes(l.corps).corps, l.entete, new Map([...table(modele.images), ...table(l.images)]))
      }
      const bilan = modele.dossiers.map((d): Essai => {
        const l = lettres.find((x) => x.edition === d.edition)
        if (!l || l.motif) return { dossier: d, pages: 0, problemes: [l?.motif ?? 'Ce dossier n’a pas été rempli.'] }
        const f = mettre(l)
        const vides = new Set<string>()
        f.corps.querySelectorAll('[data-rv-i]').forEach((x) => {
          if ((x.textContent ?? '').trim().length === 0 && !x.querySelector('img')) vides.add(noms.get(Number(x.getAttribute('data-rv-i'))) ?? 'un champ')
        })
        const problemes = [...vides].map((v) => `« ${v} » est vide dans ce dossier`)
        if (zonesTropPleines(f) > 0) problemes.push('Un cadre de l’en-tête (adresse, références) est trop petit pour ce dossier')
        const base = avant?.find((x) => x.edition === d.edition && !x.motif)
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
    if (!modele || edition === null || !dans) return null
    const l = await rafraichir(modele, edition)
    return l ? dessinerLettre(dans, modele.styles, sansSondes(l.corps).corps, l.entete, new Map([...table(modele.images), ...table(l.images)])) : null
  }

  useEffect(() => {
    if (!finale) return
    void dessinerFinale(hoteFinale.current).then((f) => { if (f) setPages(f.pages) })
    // Redessinee a chaque dossier choisi ; le texte ne change pas tant qu'elle est montree.
  }, [finale, edition, modele])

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
      const chemin = await appeler<string | null>('EcranModelesCourriers.Pdf', `${modele.code}-${edition}`, true)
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
  const sansPapier = edition === null ? 'Aucun courrier de ce modèle n’a ses données dans la base : il n’y a pas de dossier avec lequel l’imprimer.' : undefined
  const titres: Record<Onglet, string> = {
    modeles: `Modèles (${vue?.modeles.length ?? 0})`, essai: 'Essai', versions: `Versions (${modele?.versions.length ?? 0})`,
  }
  const forme = (c: 'gras' | 'italique' | 'souligne' | 'puces' | 'numeros', nom: string, dessin: React.ReactNode) => (
    <button type="button" className="rig-bouton rig-mc-forme" aria-label={nom} title={nom} aria-pressed={style[c]} disabled={!modifiable}
            onMouseDown={(e) => e.preventDefault()} onClick={() => editeur.current?.commande(c)}>{dessin}</button>
  )

  return (
    <div className="rig-proc__corps rig-mc" data-saisie-tenue="">
      <style>{Css}</style>

      <section ref={cadre} className="rig-zone rig-panneau rig-mc-zone" aria-label="La lettre">
        <div className="rig-mc-tete">
          <div className="rig-zone__titre">{modele ? modele.libelle : 'La lettre'}</div>
          {modele && <span className="rig-mc-aide">{modele.code}</span>}
          {modele && modele.dossiers.length > 0 && (
            <select className="rig-saisie-champ__saisie" aria-label="Dossier de la lettre" value={edition ?? ''} onChange={(e) => setEdition(Number(e.target.value))}>
              {modele.dossiers.map((d) => <option key={d.edition} value={d.edition}>{nomDossier(d)}</option>)}
            </select>
          )}
          {modele && modele.dossiers.length === 0 && <span className="rig-etat rig-etat--attente" title={sansPapier}>Sans dossier</span>}
          {modele && <span className="rig-etat">{pluriel(pages, 'page')}</span>}
          {modele && !modele.peutModifier && <span className="rig-etat rig-etat--attente">Lecture seule</span>}
        </div>
        {modele && (
          <div className="rig-mc-tete">
            <div className="rig-zone__actions" role="toolbar" aria-label="Mise en forme">
              {forme('gras', 'Gras (Ctrl+B)', <b>G</b>)}
              {forme('italique', 'Italique (Ctrl+I)', <i>I</i>)}
              {forme('souligne', 'Souligné (Ctrl+U)', <u>S</u>)}
              {forme('puces', 'Liste à puces', '•')}
              {forme('numeros', 'Liste numérotée', '1.')}
              <button type="button" className="rig-bouton" disabled={!modifiable} title="Insérer un champ au curseur (ou tapez « { »)"
                      onMouseDown={(e) => e.preventDefault()} onClick={() => { editeur.current?.redonnerLaMain(); editeur.current?.ouvrirMenu() }}>+ Champ</button>
              <button type="button" className="rig-bouton rig-mc-forme" aria-label="Annuler (Ctrl+Z)" title="Annuler (Ctrl+Z)" disabled={!modifiable || !gestes.annuler}
                      onMouseDown={(e) => e.preventDefault()} onClick={() => editeur.current?.annuler()}>↶</button>
              <button type="button" className="rig-bouton rig-mc-forme" aria-label="Refaire (Ctrl+Y)" title="Refaire (Ctrl+Y)" disabled={!modifiable || !gestes.retablir}
                      onMouseDown={(e) => e.preventDefault()} onClick={() => editeur.current?.retablir()}>↷</button>
            </div>
            <div className="rig-zone__actions">
              <button type="button" className="rig-bouton" aria-pressed={repere} disabled={finale}
                      title="Montre à l’écran les champs, les passages communs, les paragraphes modifiés et ce que ce dossier ne remplit pas ; rien ne s’imprime"
                      onClick={() => setRepere((r) => !r)}>Afficher les repères</button>
              <button type="button" className="rig-bouton" aria-pressed={finale} disabled={edition === null} title={sansPapier ?? 'La lettre telle qu’elle sort de l’imprimante'}
                      onClick={() => setFinale((f) => !f)}>Lettre finale</button>
            </div>
            <div className="rig-zone__actions" style={{ marginLeft: 'auto' }}>
              <button type="button" className="rig-bouton" disabled={occupe || edition === null} title={sansPapier} onClick={() => void apercuPdf()}>Aperçu PDF</button>
              <button type="button" className="rig-bouton" disabled={occupe || edition === null} title={sansPapier} onClick={() => void imprimer()}>Imprimer…</button>
              <button type="button" className="rig-bouton rig-bouton--fort" disabled={!ecarts || occupe || finale} onClick={() => { setPartout(null); setConfirmer(true) }}>
                Enregistrer…
              </button>
            </div>
          </div>
        )}
        {message && <p className="rig-mc-aide" role="status">{message}</p>}
        {!vue && <p className="rig-mc-aide" role="status">Lecture des modèles du greffe…</p>}
        {vue?.message && <p className="rig-mc-aide" role="status">{vue.message}</p>}
        {ouverture && <p className="rig-mc-aide" role="status">Ouverture de {ouverture}…</p>}
        {!finale && fois > 1 && (
          <p className="rig-mc-aide">Un passage sort {fois} fois avec ce dossier : ici vous en écrivez le modèle une fois, « Lettre finale » les montre toutes.</p>
        )}

        {enAttente && (
          <div className="rig-mc-dialogue" role="dialog" aria-label="Changements non enregistrés">
            <div>Ce courrier a des changements non enregistrés. Ouvrir <b>{enAttente}</b> les perd.</div>
            <div className="rig-zone__actions">
              <button type="button" className="rig-bouton rig-bouton--fort" onClick={() => setEnAttente(null)}>Rester sur ce courrier</button>
              <button type="button" className="rig-bouton" onClick={() => void ouvrir(enAttente)}>Perdre les changements</button>
            </div>
          </div>
        )}

        {confirmer && ecarts && modele && (
          <div className="rig-mc-dialogue" role="dialog" aria-label="Enregistrer une version">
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
            {(!essais || essaiPerime) && modele.dossiers.length > 0 && (
              <div>Ce texte n’a pas été essayé sur de vrais dossiers.{' '}
                <button type="button" className="rig-bouton rig-bouton--plat" disabled={occupe} onClick={() => void essayer()}>L’essayer</button></div>
            )}
            <div className="rig-zone__actions">
              <button type="button" className="rig-bouton rig-bouton--fort" disabled={occupe || (passagesChanges.length > 0 && partout === null)}
                      onClick={() => void enregistrer()}>Enregistrer la version {modele.derniere + 1}</button>
              <button type="button" className="rig-bouton" onClick={() => setConfirmer(false)}>Continuer à modifier</button>
              <button type="button" className="rig-bouton" onClick={toutAnnuler}>Abandonner les changements</button>
            </div>
          </div>
        )}

        <div ref={defile} className="rig-mc-defile" onScroll={() => editeur.current?.fermerMenu()}>
          <div className="rig-mc-scene" hidden={!modele}>
            <div className="rig-mc-echelle" style={{ width: largeur * echelle, height: hauteur * pages * echelle }}>
              <div ref={hote} key={modele ? `${modele.code}#${modele.version}` : 'vide'} className="rig-mc-hote" data-testid="feuille"
                   style={{ transform: `scale(${echelle})`, display: finale ? 'none' : 'block' }} />
              <div ref={hoteFinale} className="rig-mc-hote" data-testid="lettre-finale" aria-label="Lettre finale"
                   style={{ transform: `scale(${echelle})`, display: finale ? 'block' : 'none' }} />
            </div>
          </div>
        </div>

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

      <section className="rig-zone rig-panneau rig-mc-zone" aria-label="Modèles, essai et versions">
        <div className="rig-mc-onglets" role="tablist" aria-label="Outils de la lettre">
          {(['modeles', 'essai', 'versions'] as const).map((o) => (
            <button key={o} type="button" role="tab" aria-selected={onglet === o} className="rig-bouton rig-bouton--plat" onClick={() => setOnglet(o)}>{titres[o]}</button>
          ))}
        </div>
        {onglet === 'modeles' && (
          <input type="search" className="rig-saisie-champ__saisie" aria-label="Chercher un modèle" placeholder="Chercher un modèle (nom ou code)" value={recherche}
                 onChange={(e) => setRecherche(e.target.value)} />
        )}
        <div className="rig-mc-defile" role="tabpanel" aria-label={titres[onglet]}>
          {onglet === 'modeles' && (
            <ul className="rig-mc-liste" aria-label="Modèles de courriers du greffe">
              {filtres.slice(0, 200).map((m) => (
                <li key={m.code}>
                  <button type="button" className="rig-mc-ligne" aria-current={m.code === modele?.code} onClick={() => choisirModele(m.code)}>
                    <span className="rig-mc-ligne__tete">
                      <b>{m.libelle || m.code}</b>
                      {m.version > 1 && <span className="rig-etat rig-etat--ok" title="Modifié dans l’application">v{m.version}</span>}
                    </span>
                    <span className="rig-mc-aide">{m.code}{m.editions > 0 ? ` · ${pluriel(m.editions, 'courrier')}` : ''}</span>
                  </button>
                </li>
              ))}
              {filtres.length > 200 && <li className="rig-mc-aide">{filtres.length - 200} autres modèles : précisez la recherche.</li>}
              {vue && filtres.length === 0 && <li className="rig-mc-aide">Aucun modèle ne correspond.</li>}
            </ul>
          )}

          {onglet === 'essai' && (
            <>
              <p className="rig-mc-aide" style={{ marginBottom: 10 }}>
                {modele && modele.dossiers.length > 0
                  ? 'La lettre en cours, remplie avec les derniers vrais courriers de ce modèle : un champ vide, un cadre d’adresse trop petit ou une page de plus ressortent.'
                  : 'Aucun courrier de ce modèle n’a ses données dans la base : il n’y a pas de dossier pour l’essayer.'}
              </p>
              {modele && modele.dossiers.length > 0 && (
                <button type="button" className="rig-bouton rig-bouton--fort" disabled={occupe} onClick={() => void essayer()}>
                  {essais ? 'Essayer de nouveau' : `Essayer sur ${pluriel(modele.dossiers.length, 'vrai')} ${modele.dossiers.length > 1 ? 'courriers' : 'courrier'}`}
                </button>
              )}
              {essais && (
                <>
                  <p style={{ margin: '10px 0 4px' }}>
                    <b>{pluriel(essais.length - aRevoir, 'lettre')}</b> correcte{essais.length - aRevoir > 1 ? 's' : ''}{' · '}<b>{aRevoir}</b> à revoir
                  </p>
                  {essaiPerime && ecarts && <p className="rig-mc-aide" style={{ marginBottom: 6 }}>La lettre a changé depuis cet essai.</p>}
                  <ul className="rig-mc-liste" aria-label="Résultat de l’essai">
                    {essais.map((r) => (
                      <li key={r.dossier.edition}>
                        <button type="button" className="rig-mc-ligne" aria-current={r.dossier.edition === edition} onClick={() => setEdition(r.dossier.edition)}>
                          <span className="rig-mc-ligne__tete">
                            <b>{r.dossier.libelle}</b>
                            <span className={`rig-etat ${r.problemes.length > 0 ? 'rig-etat--alerte' : 'rig-etat--ok'}`}>{r.problemes.length > 0 ? 'À revoir' : 'Correcte'}</span>
                          </span>
                          <span className="rig-mc-aide">{r.dossier.demande} · {jour(r.dossier.le)}{r.pages > 0 ? ` · ${pluriel(r.pages, 'page')}` : ''}</span>
                          {r.problemes.map((pb) => <span key={pb} className="rig-mc-probleme">{pb}</span>)}
                        </button>
                      </li>
                    ))}
                  </ul>
                </>
              )}
            </>
          )}

          {onglet === 'versions' && modele && (
            <ul className="rig-mc-liste" aria-label="Versions de la lettre">
              {[...modele.versions].reverse().map((v) => (
                <li key={v.numero} style={{ display: 'grid', gap: 3, padding: '6px 4px' }}>
                  <div><b>Version {v.numero}</b> · {v.auteur}{v.le ? ` · ${quand(v.le)}` : ''}</div>
                  <div className="rig-mc-aide">{v.resume}</div>
                  <div>
                    {v.numero === modele.derniere && !ecarts
                      ? <span className="rig-etat rig-etat--ok">Dans la lettre</span>
                      : modele.peutModifier && (
                        <button type="button" className="rig-bouton rig-bouton--plat" aria-label={`Rétablir la version ${v.numero}`} onClick={() => void retablir(v)}>Rétablir</button>
                      )}
                  </div>
                </li>
              ))}
            </ul>
          )}
        </div>
      </section>

      {/* L'essai se met en page hors de la vue ; la feuille a imprimer aussi, hors de l'application (voir Css). */}
      <div ref={hoteEssai} className="rig-mc-hors-vue" aria-hidden="true" />
      {createPortal(<div className="rig-mc-impression rig-mc-hors-vue" aria-hidden="true"><div ref={hoteImpression} /></div>, document.body)}
    </div>
  )
}

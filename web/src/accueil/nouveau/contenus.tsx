// CE QUE MONTRE CHAQUE WIDGET (/draft conv-2689). Un widget recoit la place qu'il a, largeur et hauteur utiles en unites
// de la page (--na-u), et en montre autant qu'il peut : un nombre, une ligne, dix, deux colonnes. Le reste defile.
// Widgets.tsx tient la grille, la souris et le cadre ; ici, rien que le contenu.

import type { CSSProperties, ReactNode } from 'react'
import { IconeMenu, type NomIcone } from '../IconeMenu'
import type { LigneWidgetVue, ListeWidgetVue, NouvelAccueilVue, WidgetsVue } from '../types'
import { BAS, ETROIT } from './carte'
import { DESSINS } from './dessins'
import { insecable, majuscule, somme, TEINTE_ETAT, totalEnAttente, type Action } from './operations'

export interface ProprietesContenu {
  vue: NouvelAccueilVue
  /** La place utile, en unites de la page. */
  large: number
  haut: number
  /** L'heure qu'il est, en heures decimales. */
  heure: number
  agir: (a: Action) => void
}

/** Un état des dossiers d'une carte, et son nombre. */
export interface Part {
  /** Ce que portent les lignes comptées (data-etat) : viser la part efface les autres. */
  cle: string
  nombre: number
  nom: string
  /** La couleur du nombre écrit. */
  texte: string
}

export interface Widget {
  nom: string
  /** Le nom quand la place manque. */
  court: string
  icone: NomIcone
  /** Ce qu'ouvre son titre. */
  ouvrir?: (vue: NouvelAccueilVue) => Action
  /** Le compteur a cote du titre. */
  nombre?: (vue: NouvelAccueilVue) => number | null
  /** Ce que comptent ses dossiers, le plus pressant d'abord. */
  parts?: (vue: NouvelAccueilVue, heure: number) => Part[]
  /** Faux : le contenu détaille déjà ces comptes, rien ne s'écrit ni ne se trie sous le dessin. */
  comptes?: false
  /** Ces lignes sont des exemples, pas les donnees du greffe. */
  exemple?: (vue: NouvelAccueilVue) => boolean
  permis?: (vue: NouvelAccueilVue) => boolean
  Corps: (p: ProprietesContenu) => ReactNode
}

const largeurArticle = (haut: number) => haut < 8 ? 15 : ETROIT
/** La hauteur d'une ligne de deux textes : au moins, et au plus quand il y a de la place. */
const LIGNE = 2.5, LIGNE_HAUTE = 3.05

const teinte = (gravite: number) => gravite > 0 ? ` na-${TEINTE_ETAT[gravite]}` : ''
const pluriel = (n: number, un: string, plusieurs: string) => (n > 1 ? plusieurs : un)

// ---------------- Les comptes ----------------

const part = (etat: number, nombre: number, nom: string): Part => ({ cle: String(etat), nombre, nom, texte: `var(--na-${TEINTE_ETAT[etat]}-texte)` })
/** Ce qui compte sans presser : les audiences passees, les taches que la liste ne montre pas. */
const neutre = (nombre: number, nom: string): Part => ({ cle: '0', nombre, nom, texte: 'var(--na-second)' })
const compter = (l: readonly { gravite: number }[], gravite: number) => l.filter((x) => x.gravite === gravite).length
/** Les trois etats d'une liste ; un etat sans dossier n'a pas de couleur. */
const parEtat = (l: readonly { gravite: number }[], presse: (n: number) => string = () => 'bientôt', reste = 'à faire'): Part[] =>
  [part(3, compter(l, 3), 'en retard'), part(2, compter(l, 2), presse(compter(l, 2))), part(1, compter(l, 1), reste)].filter((p) => p.nombre > 0)
/** La teinte d'un mode d'arrivee, du plus frequent au plus rare. */
const teinteMode = (i: number) => `color-mix(in srgb, var(--na-accent) ${[100, 62, 34][i] ?? 20}%, var(--na-surface))`

// ---------------- Les morceaux communs ----------------

function Gros({ nombre, texte, presse }: { nombre: ReactNode, texte: string, presse?: boolean }) {
  return <div className={'na-w__gros' + (presse ? ' na-relancer' : '')}><b>{nombre}</b>{texte}</div>
}

/** Un nombre, et les premiers noms dessous s'il y a la place. */
function Petit({ nombre, texte, presse, noms, haut }: { nombre: ReactNode, texte: string, presse?: boolean, noms: [string, number][], haut: number }) {
  const place = haut > 8 ? Math.floor((haut - 5.2) / 1.8) : 0
  return (
    <>
      <Gros nombre={nombre} texte={texte} {...(presse ? { presse } : {})} />
      {place > 0 && noms.length > 0 && <div className="na-w__noms">{noms.slice(0, place).map(([nom, gravite], i) => <p key={i} className={teinte(gravite)} data-etat={gravite}>{nom}</p>)}</div>}
    </>
  )
}

/** Des lignes entieres, jamais une moitie : la hauteur de chacune s'ajuste a la place. Deux colonnes quand c'est large ;
 *  `coupe` : elles se lisent alors de haut en bas, la seconde commence a cette ligne. */
function Liste({ lignes, large, haut, coupe }: { lignes: ReactNode[], large: number, haut: number, coupe?: number }) {
  const tiennent = Math.max(1, Math.floor((haut + .28) / LIGNE)), colonnes = large >= 35 && lignes.length > tiennent ? 2 : 1
  const enColonnes = colonnes > 1 && coupe, rangs = enColonnes ? Math.max(coupe, lignes.length - coupe) : Math.ceil(lignes.length / colonnes), vus = Math.min(tiennent, Math.max(rangs, 2)), hauteur = Math.min(LIGNE_HAUTE, haut / vus)
  return <div className="na-w__liste" style={{ '--na-ligne': hauteur.toFixed(3), gridTemplateColumns: `repeat(${colonnes}, minmax(0, 1fr))`, ...(enColonnes ? { gridAutoRows: 'auto' } : {}), maxHeight: `calc(var(--na-u) * ${(hauteur * tiennent).toFixed(3)})` } as CSSProperties}>{enColonnes ? [lignes.slice(0, coupe), lignes.slice(coupe)].map((l, i) => <div key={i} className="na-w__colonne">{l}</div>) : lignes}</div>
}

const Vide = ({ children }: { children: ReactNode }) => <p className="na-w__vide">{children}</p>

/** Une ligne qui ouvre quelque chose : un trait a la couleur de l'etat, un nom, un detail, un repere a droite. */
function Ligne({ nom, detail, repere, gravite = 0, calme, passe, avatar, icone, titre, ouvrir }: {
  nom: string, detail?: string, repere?: ReactNode, gravite?: number, /** Un repere qui ne presse pas. */ calme?: boolean, passe?: boolean, avatar?: string, icone?: ReactNode, titre?: string, ouvrir?: () => void
}) {
  const dedans = (
    <>
      {avatar !== undefined ? <u className="na-w__avatar">{avatar}</u> : icone ?? <i />}
      <span><b>{insecable(nom)}</b>{detail && insecable(majuscule(detail))}</span>
      {repere !== undefined && repere !== '' && <em className={calme ? 'na-w__calme' : ''}>{repere}</em>}
    </>
  )
  const classe = `na-w__ligne${teinte(gravite)}${passe ? ' na-w__ligne--passee' : ''}`
  return ouvrir ? <button type="button" className={classe} title={titre ?? [nom, detail].filter(Boolean).join(', ')} data-etat={gravite} onClick={ouvrir}>{dedans}</button> : <div className={classe} data-etat={gravite} title={[nom, detail].filter(Boolean).join(', ')}>{dedans}</div>
}

// ---------------- Les widgets lus dans la base ----------------

type Lecture = keyof WidgetsVue['lectures']
const enPanne = (l: ListeWidgetVue) => !['serveur', 'demo', 'lecture'].includes(l.mode)
/** La liste quand elle est lue : null pendant la lecture, en panne, ou sans droit. */
const connue = (l: ListeWidgetVue | null) => (l && !enPanne(l) && l.mode !== 'lecture' ? l : null)

/** Le contenu d'un widget lu dans la base ; pendant la lecture et en panne, il le dit. */
const lu = (quoi: Lecture, Dessin: (p: ProprietesContenu & { liste: ListeWidgetVue }) => ReactNode): Partial<Widget> & Pick<Widget, 'Corps'> => ({
  ouvrir: ({ widgets }) => ({ geste: 'ouvrir', valeur: widgets.lectures[quoi]?.ecran ?? '' }),
  permis: ({ widgets }) => widgets.lectures[quoi] !== null,
  nombre: ({ widgets }) => connue(widgets.lectures[quoi])?.total ?? null,
  parts: ({ widgets }) => parEtat(connue(widgets.lectures[quoi])?.lignes ?? []),
  exemple: ({ widgets }) => widgets.lectures[quoi]?.mode === 'demo',
  Corps: (p) => {
    const liste = p.vue.widgets.lectures[quoi]
    if (!liste) return null
    if (liste.mode === 'lecture') return <Vide>Lecture…</Vide>
    return enPanne(liste) ? <Vide>{liste.message ?? 'La base du greffe ne répond pas.'}</Vide> : <Dessin {...p} liste={liste} />
  },
})

const ouvrirLigne = (agir: (a: Action) => void, ecran: string, l: LigneWidgetVue) => () => agir(l.numero ? { geste: 'numero', valeur: l.numero } : { geste: 'ouvrir', valeur: l.ecran ?? ecran })

const enHeure = (h: number) => { const m = Math.round(h * 60); return `${Math.floor(m / 60)} h${m % 60 ? ` ${String(m % 60).padStart(2, '0')}` : ''}` }
const enDuree = (h: number) => { const m = Math.max(1, Math.round(h * 60)); return m < 60 ? `${m} min` : enHeure(h) }

/** La journee en une bande : les audiences du jour, et l'heure qu'il est. Une audience sans duree connue vaut une heure. */
function Bande({ heures, heure, large }: { heures: number[], heure: number, large: number }) {
  const debut = Math.min(8, ...heures.map(Math.floor)), fin = Math.max(18, ...heures.map((h) => Math.ceil(h + 1))), part = (h: number) => `${(h - debut) / (fin - debut) * 100}%`
  const pas = Math.ceil((fin - debut) / (large < 16 ? 2 : 5)), reperes = Array.from({ length: Math.floor((fin - debut) / pas) + 1 }, (_, i) => debut + i * pas)
  return (
    <div className="na-w__bande" aria-hidden="true">
      <p>
        {heures.map((h, i) => <i key={i} className={h + 1 < heure ? 'na-w__passe' : ''} style={{ left: part(h), width: `${100 / (fin - debut)}%` }} />)}
        {heure >= debut && heure <= fin && <u style={{ left: part(heure) }} />}
      </p>
      {reperes.map((h) => <small key={h} style={{ left: part(h) }}>{h} h</small>)}
    </div>
  )
}

const passee = (l: LigneWidgetVue, heure: number) => l.heure !== null && l.heure + 1 < heure

function Audiences({ liste, large, haut, heure, agir }: ProprietesContenu & { liste: ListeWidgetVue }) {
  const jour = liste.lignes.filter((l) => l.heure !== null), suivante = jour.find((l) => l.heure! > heure), vers = () => agir({ geste: 'ouvrir', valeur: liste.ecran })
  const vues = liste.lignes.map((l, i) => {
    const finie = passee(l, heure)
    return <Ligne key={i} nom={l.nom} detail={l.detail} repere={l.repere} gravite={finie ? 0 : l.gravite} calme={finie || l.gravite < 2} passe={finie} ouvrir={vers} />
  })
  if (!vues.length) return large < ETROIT ? <Gros nombre={0} texte="à venir" /> : <Vide>Aucune audience à venir.</Vide>
  if (large < ETROIT) {
    const noms = liste.lignes.map((l): [string, number] => [`${l.repere}, ${l.nom.toLowerCase()}`, l.heure === null || passee(l, heure) ? 0 : l.gravite])
    return suivante ? <Petit nombre={suivante.repere} texte={suivante.nom} noms={noms} haut={haut} /> : <Petit nombre={jour.length} texte={jour.length ? pluriel(jour.length, 'passée', 'passées') : "aujourd'hui"} noms={noms} haut={haut} />
  }
  // Une seule ligne : la prochaine audience, son heure à droite.
  if (haut < BAS) return <Liste lignes={suivante ? vues.slice(liste.lignes.indexOf(suivante)) : vues} large={large} haut={haut} />
  if (!jour.length) return <><p className="na-w__phrase"><b>Aucune aujourd'hui.</b>{haut > 4.4 && large > 17 && ' Les suivantes :'}</p><Liste lignes={vues} large={large} haut={haut - 1.75} /></>
  const bande = <Bande heures={jour.map((l) => l.heure!)} heure={heure} large={large} />
  if (haut < 7.5) return <><p className="na-w__phrase">{suivante ? <><b>{suivante.nom}</b> dans {enDuree(suivante.heure! - heure)}</> : <b>Plus d'audience aujourd'hui</b>}</p>{bande}</>
  return haut < 11.4 ? <Liste lignes={vues} large={large} haut={haut} /> : <><Liste lignes={vues} large={large} haut={haut - 3.9} />{bande}</>
}

/** Les arrivees heure par heure, de 8 h a maintenant au moins. */
function Barres({ heures, heure }: { heures: number[], heure: number }) {
  const pleines = heures.flatMap((n, h) => (n ? [h] : [])), debut = Math.min(8, ...pleines), fin = Math.max(Math.min(17, Math.floor(heure)), 11, ...pleines), plus = Math.max(1, ...heures)
  return <div className="na-w__barres" aria-hidden="true">{heures.slice(debut, fin + 1).map((n, i) => <i key={i} className={n ? '' : 'na-w__rien'} title={`${debut + i} h : ${n}`} style={{ height: n ? `${n / plus * 100}%` : undefined }} />)}</div>
}

function Arrivees({ liste, large, haut, heure }: ProprietesContenu & { liste: ListeWidgetVue }) {
  const texte = liste.total ? 'depuis ce matin' : "aujourd'hui", barres = liste.total > 0 && <Barres heures={liste.heures} heure={heure} />
  if (large < ETROIT || haut < BAS) {
    if (haut < 8) return <div className="na-w__rangee"><Gros nombre={liste.total} texte={liste.total ? '' : texte} />{barres}</div>
    return <><Gros nombre={liste.total} texte={texte} /><div className="na-w__rangee" style={{ height: `calc(var(--na-u) * ${Math.min(haut - 6, 9).toFixed(2)})` }}>{barres}</div></>
  }
  const modes = haut < 8 ? [] : liste.lignes.slice(0, Math.min(4, Math.floor((haut - 5.2) / 2)))
  return (
    <>
      <div className="na-w__rangee na-w__rangee--large" style={{ height: `calc(var(--na-u) * ${(haut - modes.length * 2 - (modes.length ? .6 : .1)).toFixed(2)})` }}><Gros nombre={liste.total} texte={texte} />{barres}</div>
      {modes.map((m, i) => <p key={m.nom} className="na-w__mode"><i style={{ background: teinteMode(i) }} /><span>{m.nom}</span><b>{m.nombre}</b></p>)}
    </>
  )
}

/** Les alertes du greffe, comme la tuile « A traiter » de l'ancien accueil : par categorie, repliable ; un clic ouvre l'ecran qui traite l'alerte.
 *  Large, la liste continue dans une seconde colonne, qui commence toujours par le titre d'une categorie. */
function Alertes({ vue: { familles, comptes }, large, haut, agir }: ProprietesContenu) {
  if (!comptes.connus) return <p className="na-w__vide" title={comptes.detail ?? undefined}>{comptes.note}</p>
  const attentes = familles.flatMap((f) => f.attentes)
  if (large < ETROIT) return <Petit nombre={somme(attentes)} texte="en attente" presse={attentes.some((a) => a.gravite === 3)} noms={familles.map((f) => [`${somme(f.attentes)} ${f.nom}`, 0])} haut={haut} />
  if (!familles.length) return <Vide>Aucune alerte en ce moment.</Vide>
  const debuts: number[] = [], lignes: ReactNode[] = []
  for (const f of familles) {
    debuts.push(lignes.length)
    lignes.push(
      <button key={f.code} type="button" className="na-w__famille" aria-expanded={!f.repliee} title={`${f.repliee ? 'Déplier' : 'Replier'} : ${f.nom}`} onClick={() => agir({ geste: 'repli', valeur: f.categorie })}>
        <i aria-hidden="true">›</i><span>{f.nom}</span><b>{somme(f.attentes)}</b>
      </button>)
    if (!f.repliee) lignes.push(...f.attentes.map((a) => <Ligne key={a.id} nom={a.nom} repere={a.nombre} gravite={a.gravite} titre={`Ouvrir : ${a.nom}`} ouvrir={() => agir({ geste: 'alerte', valeur: a.id })} />))
  }
  // La coupure qui laisse les deux colonnes les plus egales ; une seule categorie reste dans la premiere.
  const rangs = (d: number) => Math.max(d, lignes.length - d), coupe = debuts.slice(1).reduce((m, d) => (rangs(d) < rangs(m) ? d : m), lignes.length)
  return <Liste lignes={lignes} large={large} haut={haut} coupe={coupe} />
}

// ---------------- Le catalogue ----------------

const COCHE = <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M2.6 6.4 5 8.8l4.5-5.4" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" /></svg>

/** Un widget qui liste ce que la base rend : un nombre a l'etroit, des lignes sinon. */
const liste = (quoi: Lecture, mots: { vide: string, petit: (l: ListeWidgetVue) => [number, string, boolean?], avatar?: boolean }) => lu(quoi, ({ liste: l, large, haut, agir }) => {
  if (large < ETROIT) { const [n, texte, presse] = mots.petit(l); return <Petit nombre={n} texte={texte} {...(presse ? { presse } : {})} noms={l.lignes.map((x) => [x.nom, x.gravite])} haut={haut} /> }
  if (!l.lignes.length) return <Vide>{mots.vide}</Vide>
  const feuillet = DESSINS[quoi]?.feuillet
  return <Liste large={large} haut={haut} lignes={l.lignes.map((ligne, i) => (
    <Ligne key={i} nom={ligne.nom} detail={ligne.detail} gravite={ligne.gravite} calme={!feuillet && ligne.gravite < 2}
           repere={feuillet && ligne.repere ? <>{ligne.repere}{feuillet}</> : ligne.repere}
           {...(mots.avatar ? { avatar: ligne.detail.charAt(0).toUpperCase() } : {})} ouvrir={ouvrirLigne(agir, l.ecran, ligne)} />
  ))} />
})

/** Les taches pas encore cochees ; null pendant la lecture et en panne. */
function aFaire({ widgets: { lectures, cochees } }: NouvelAccueilVue) {
  const taches = connue(lectures.taches)
  return taches && taches.total - taches.lignes.filter((l) => cochees.includes(l.id)).length
}

export const WIDGETS: Readonly<Record<string, Widget>> = {
  taches: {
    nom: 'Mes tâches du jour', court: 'Tâches', icone: 'liste-cochee',
    ...lu('taches', ({ vue, liste, large, haut, agir }) => {
      const faite = (id: string) => vue.widgets.cochees.includes(id), reste = liste.lignes.filter((l) => !faite(l.id))
      if (large < ETROIT) return <Petit nombre={aFaire(vue)} texte="à faire" noms={reste.map((l) => [l.nom, l.gravite])} haut={haut} />
      if (!liste.lignes.length) return <Vide>Rien ne t'attend.</Vide>
      return <Liste large={large} haut={haut} lignes={liste.lignes.map((l) => (
        <div key={l.id} className={`na-w__ligne${teinte(l.gravite)}${faite(l.id) ? ' na-w__ligne--faite' : ''}`} data-etat={faite(l.id) ? 'faite' : l.gravite}>
          <button type="button" className="na-w__case" role="checkbox" aria-checked={faite(l.id)} aria-label={`Fait : ${l.nom}`} title={faite(l.id) ? 'Remettre à faire' : "Cocher pour aujourd'hui"} onClick={() => agir({ geste: 'cocher', valeur: l.id })}>{COCHE}</button>
          <button type="button" className="na-w__texte" title={`Ouvrir : ${l.nom}, ${l.detail}`} onClick={ouvrirLigne(agir, liste.ecran, l)}><b>{insecable(l.nom)}</b>{insecable(l.detail)}</button>
          <em className={l.gravite < 2 || faite(l.id) ? 'na-w__calme' : ''}>{l.repere}</em>
        </div>
      ))} />
    }),
    nombre: aFaire,
    parts: ({ widgets: { lectures, cochees } }) => {
      const l = connue(lectures.taches)
      if (!l) return []
      const cachees = l.total - l.lignes.length
      return [...parEtat(l.lignes.filter((x) => !cochees.includes(x.id)), (n) => pluriel(n, 'urgente', 'urgentes')), ...(cachees > 0 ? [neutre(cachees, 'de plus')] : [])]
    },
  },
  alertes: {
    // La tuile « A traiter » de l'ancien accueil : les memes alertes, le meme repli, le meme clic.
    nom: 'Alertes', court: 'Alertes', icone: 'cloche', nombre: (vue) => (vue.comptes.connus ? totalEnAttente(vue) : null), exemple: (vue) => vue.comptes.note === 'exemple',
    parts: ({ familles }) => {
      const parGravite = (g: number) => somme(familles.flatMap((f) => f.attentes).filter((a) => a.gravite === g))
      return [part(3, parGravite(3), 'à relancer'), part(2, parGravite(2), 'à revoir'), part(1, parGravite(1), 'à traiter')].filter((p) => p.nombre > 0)
    },
    Corps: Alertes,
  },
  delais: {
    nom: 'Délais à tenir', court: 'Délais', icone: 'reveil',
    ...liste('delais', { vide: 'Aucune demande à traiter.', petit: (l) => { const n = l.lignes.filter((x) => x.gravite === 3).length; return n ? [n, 'hors délai', true] : [l.total, 'à traiter'] } }),
  },
  audiences: {
    nom: 'Audiences du jour', court: 'Audiences', icone: 'marteau', ...lu('audiences', Audiences),
    parts: ({ widgets }, heure) => {
      const jour = connue(widgets.lectures.audiences)?.lignes.filter((l) => l.heure !== null) ?? [], finies = jour.filter((l) => passee(l, heure)).length
      return [...parEtat(jour.filter((l) => !passee(l, heure)), undefined, 'à venir'), ...(finies ? [neutre(finies, pluriel(finies, 'passée', 'passées'))] : [])]
    },
  },
  ordonnances: { nom: 'Ordonnances à signer', court: 'À signer', icone: 'signature', ...liste('ordonnances', { vide: 'Rien à signer.', petit: (l) => [l.total, 'à signer'] }) },
  collegues: {
    nom: 'Ouverts par un collègue', court: 'Collègues', icone: 'cadenas',
    ...liste('collegues', { vide: "Aucun dossier n'est tenu par un collègue.", petit: (l) => [l.total, pluriel(l.total, 'ouvert', 'ouverts')], avatar: true }),
  },
  arrivees: { nom: 'Arrivées du jour', court: 'Arrivées', icone: 'corbeille-arrivee', ...lu('arrivees', Arrivees), comptes: false,
    parts: ({ widgets }) => {
      const modes = connue(widgets.lectures.arrivees)?.lignes.filter((m) => m.nombre > 0) ?? [], autres = somme(modes.slice(3))
      return [...modes.slice(0, 3), ...(autres ? [{ nom: 'Autres', nombre: autres }] : [])].map((m, i) => ({ cle: `mode-${i}`, nombre: m.nombre, nom: m.nom, texte: 'var(--na-accent-texte)' }))
    },
  },
  actualites: {
    nom: 'Actualités du greffe', court: 'Actualités', icone: 'megaphone', ouvrir: () => ({ geste: 'rediger' }), nombre: (vue) => vue.actualites.length,
    parts: ({ actualites }) => {
      const alertes = actualites.filter((a) => a.filet === 'act-fraude').length, autres = actualites.length - alertes
      return [part(3, alertes, pluriel(alertes, 'alerte', 'alertes')), part(1, autres, 'à lire')].filter((p) => p.nombre > 0)
    },
    Corps: ({ vue: { actualites }, large, haut, agir }) => {
      const [une] = actualites, alerte = actualites.some((a) => a.filet === 'act-fraude'), lire = () => agir({ geste: 'rediger' })
      if (large < largeurArticle(haut)) return <Gros nombre={actualites.length} texte={alerte ? 'alerte fraude' : pluriel(actualites.length, 'actualité', 'actualités')} presse={alerte} />
      if (!une) return <Vide>Aucune actualité en ce moment.</Vide>
      if (actualites.length > 1) return <Liste large={large} haut={haut} lignes={actualites.map((a, i) => <Ligne key={i} nom={a.titre} detail={a.message} gravite={a.filet === 'act-fraude' ? 3 : 1} ouvrir={lire} />)} />
      return <button type="button" className="na-w__article" title="Lire l'actualité" onClick={lire}><b>{insecable(une.titre)}</b><span style={{ WebkitLineClamp: Math.max(1, Math.floor((haut - 1.9) / 1.55)) }}>{insecable(une.message)}</span></button>
    },
  },
  // Son contenu se saisit : Widgets.tsx (PenseBete) le dessine, il tient le texte en cours de frappe.
  note: { nom: 'Pense-bête', court: 'Pense-bête', icone: 'plume', Corps: () => null },
  performance: {
    // TRA-003 : les mesures sont celles de la base du greffe ; sans serveur, des exemples (Pont/ChiffresAccueil.cs).
    nom: 'Performance', court: 'Performance', icone: 'jauge', exemple: (vue) => vue.mesuresExemple,
    parts: ({ mesures }) => {
      const tenus = mesures.filter((m) => m.statut === 'ok').length, reste = mesures.length - tenus
      return [part(2, reste, 'en cours'), part(1, tenus, pluriel(tenus, 'tenu', 'tenus'))].filter((p) => p.nombre > 0)
    },
    Corps: ({ vue: { mesures }, large, haut }) => {
      const [premiere] = mesures, tenue = (m: { statut: string }) => m.statut === 'ok', part = (n: number) => `${Math.min(100, n)}%`
      if (large < ETROIT) return <Petit nombre={premiere ? insecable(premiere.valeur) : 0} texte="traités" noms={mesures.slice(1).map((m) => [`${m.valeur} ${m.libelle.toLowerCase()}`, tenue(m) ? 1 : 2])} haut={haut} />
      return <Liste large={large} haut={haut} lignes={mesures.map((m) => (
        <div key={m.libelle} className={`na-w__mesure${tenue(m) ? ' na-w__mesure--tenue' : ''}`} data-etat={tenue(m) ? 1 : 2} title={`${m.libelle} : ${m.objectifTexte.replace(/^obj\. ?/, 'objectif ').replace('<=', '≤')}, ${tenue(m) ? 'tenu' : 'pas encore'}`}><span>{m.libelle}</span><b>{insecable(m.valeur)}</b><p><i style={{ width: part(m.part) }} /><u style={{ left: part(m.objectif) }} /></p></div>
      ))} />
    },
  },
  favoris: {
    nom: 'Mes favoris', court: 'Favoris', icone: 'grille', nombre: (vue) => vue.favoris.length,
    Corps: ({ vue: { favoris }, large, haut, agir }) => {
      if (large < ETROIT) return <Petit nombre={favoris.length} texte={pluriel(favoris.length, 'écran', 'écrans')} noms={favoris.map((f) => [f.nom, 0])} haut={haut} />
      if (!favoris.length) return <Vide>L'étoile d'un écran, dans les volets du dock, le met ici.</Vide>
      return <Liste large={large} haut={haut} lignes={favoris.map((f) => <Ligne key={f.code} nom={f.nom} detail={f.detail} repere={somme(f.attentes) || ''} calme icone={<IconeMenu ecran={f.code} classe="na-w__vue" />} ouvrir={() => agir({ geste: 'ouvrir', valeur: f.code })} />)} />
    },
  },
  equipe: {
    nom: "Activité de l'équipe", court: 'Équipe', icone: 'personnes', permis: (vue) => vue.equipe !== null, exemple: () => true,
    Corps: ({ vue, large, haut }) => {
      const gestes = vue.equipe ?? []
      if (large < ETROIT) return <Petit nombre={gestes.length} texte={pluriel(gestes.length, 'geste', 'gestes')} noms={gestes.map((g) => [`${g.agent}, ${g.depuis}`, 0])} haut={haut} />
      return gestes.length ? <Liste large={large} haut={haut} lignes={gestes.map((g, i) => <Ligne key={i} avatar={g.agent.charAt(0)} nom={g.agent} detail={`${g.verbe} ${g.objet}`} repere={g.depuis.replace(/^il y a /, '')} calme />)} /> : <Vide>Aucun geste pour l'instant.</Vide>
    },
  },
}

/** Les widgets que l'agent peut poser, dans l'ordre du menu « Ajouter un widget ». */
export const permis = (vue: NouvelAccueilVue) => Object.keys(WIDGETS).filter((id) => WIDGETS[id]!.permis?.(vue) ?? true)

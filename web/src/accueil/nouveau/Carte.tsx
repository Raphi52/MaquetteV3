// UNE CARTE du nouvel accueil (conv-2630). Le cadran : le nom en haut, l'anneau a gauche avec le nombre au centre, les
// etats a droite ; survoler un morceau de l'anneau le nomme en haut, le cliquer ouvre son ecran. Le billet (theme
// petale) : une carte gravee qui se retourne, le detail est au dos.
//
// Toutes penchent vers la souris. L'inclinaison est ecrite directement dans le style de la carte, sans passer par
// React : un rendu par mouvement de souris couterait pour rien.

import { memo, useState, type CSSProperties, type PointerEvent, type ReactNode } from 'react'
import { dessinMenu, ICONE_ECRAN, ICONE_OPERATION, IconeMenu } from '../IconeMenu'
import { Anneau, FondCadran, partsDuCadran, type MatiereCadran } from './anneaux'
import { decoupe, degradeTournant, fleur, TEINTE_ETAT } from './geometrie'
import { compte, etats, insecable, NOM_ETAT, type Action, type CarteAccueil, type Morceau } from './groupes'
import type { Habit } from './habits'

export interface ProprietesCarte {
  carte: CarteAccueil
  /** Son rang dans le groupe : il choisit son dessin. */
  rang: number
  /** Étape illustrée par cette carte, ou null quand on la manipule soi-même. */
  apercu: number | null
  habit: Habit
  agir: (action: Action) => void
}

const variables = (v: Record<string, string | number>) => v as CSSProperties

/** Penche la carte vers la souris et y fait glisser la lumiere ; `force` en degres d'un bord a l'autre. */
const pencher = (force: number) => ({
  onPointerMove(e: PointerEvent<HTMLElement>) {
    const c = e.currentTarget, r = c.getBoundingClientRect(), x = (e.clientX - r.left) / r.width, y = (e.clientY - r.top) / r.height
    c.classList.add('na-penche')
    c.style.setProperty('--na-x', x.toFixed(3))
    c.style.setProperty('--na-y', y.toFixed(3))
    c.style.setProperty('--na-rx', `${((.5 - y) * force).toFixed(1)}deg`)
    c.style.setProperty('--na-ry', `${((x - .5) * force).toFixed(1)}deg`)
  },
  onPointerLeave(e: PointerEvent<HTMLElement>) {
    e.currentTarget.classList.remove('na-penche')
    for (const nom of ['--na-x', '--na-y', '--na-rx', '--na-ry']) e.currentTarget.style.removeProperty(nom)
  },
})

function Icone({ icone }: { icone: CarteAccueil['icone'] }) {
  return <IconeMenu {...icone} classe="na-icone" />
}
const dessinDe = (icone: CarteAccueil['icone']) => dessinMenu('dessin' in icone ? icone.dessin : 'ecran' in icone ? ICONE_ECRAN[icone.ecran] ?? 'feuille' : ICONE_OPERATION[icone.operation] ?? 'feuille')

function Fleche() {
  return <svg className="na-icone" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="M5 12h14M12 5l7 7-7 7" /></svg>
}

function Nombre({ carte }: { carte: CarteAccueil }) {
  const texte = carte.valeur ?? (carte.nombre === undefined ? null : String(carte.nombre))
  return texte === null ? null : <b className={'na-nombre' + (texte.length > 3 ? ' na-nombre--long' : texte.length > 2 ? ' na-nombre--trois' : '')}>{insecable(texte)}</b>
}

function Etats({ morceaux }: { morceaux: readonly Morceau[] }) {
  return etats(morceaux).map(([gravite, nombre]) => (
    <span key={gravite} className={`na-etat na-${TEINTE_ETAT[gravite]}`}><i /><b>{nombre}</b> {NOM_ETAT[gravite]}</span>
  ))
}

/** Le nom d'un type dans une phrase (« 22 régularisations ») ; un sigle garde sa capitale (« 22 IMR à numériser »). */
const enPhrase = (nom: string) => (/^\p{Lu}{2}/u.test(nom) ? nom : nom.charAt(0).toLowerCase() + nom.slice(1))

/** Au-dela, le nom prend deux lignes : il s'ecrit plus petit, pour ne pas toucher l'anneau. */
const NOM_LONG = 30

const classes = (carte: CarteAccueil) => `na-carte na-carte--${carte.genre}${carte.nom.length > NOM_LONG ? ' na-carte--nom-long' : ''}${carte.presse ? ' na-carte--presse' : ''}${carte.principale ? ' na-carte--principale' : ''}`
/** La couleur propre de la carte : ce qui presse, la teinte de son domaine, sinon l'accent. */
function teinteDe(carte: CarteAccueil) {
  const nom = carte.presse ? ['relancer', 'relancer-texte'] : carte.domaine ? [`domaine-${carte.domaine}`, `domaine-${carte.domaine}-texte`] : ['accent', 'accent-texte']
  return { '--na-domaine': `var(--na-${nom[0]})`, '--na-domaine-texte': `var(--na-${nom[1]})` }
}

/** L'etoile d'un ecran, a cote de sa carte : un bouton dans un bouton declencherait les deux gestes. */
function Etoile({ carte, agir }: { carte: CarteAccueil, agir: (a: Action) => void }) {
  if (!carte.code) return null
  return (
    <button type="button" className={'na-etoile' + (carte.favori ? ' na-etoile--allumee' : '')} title={carte.favori ? 'Retirer des favoris' : 'Mettre en favori'}
            aria-label={`${carte.favori ? 'Retirer des favoris' : 'Mettre en favori'} : ${carte.nom}`} onClick={() => agir({ geste: 'favori', valeur: carte.code! })}>{carte.favori ? '★' : '☆'}</button>
  )
}

/** Un bouton quand un clic ouvre quelque chose, sinon un simple bloc. */
function Cadre({ carte, rang, children, agir }: { carte: CarteAccueil, rang: number, children: ReactNode, agir: (a: Action) => void }) {
  const commun = { className: classes(carte), style: variables({ ...teinteDe(carte), '--na-decale': (rang * .37 % 1).toFixed(2) }), ...pencher(9) }
  if (!carte.action) return <div {...commun}>{children}</div>
  const { action } = carte
  return <button type="button" title={carte.faire ? `${carte.faire} : ${carte.nom}` : carte.nom} {...commun} onClick={() => agir(action)}>{children}</button>
}

function Cadran({ carte, rang, habit, agir, matiere, apercu }: ProprietesCarte & { matiere: MatiereCadran }) {
  const [survole, lire] = useState<Morceau | null>(null)
  const parts = partsDuCadran(matiere, carte)
  const lu = apercu === null ? survole : parts.pleines[Math.min(parts.pleines.length - 1, apercu % 3)]?.morceau
  const contexte = { matiere, carte, parts, rang, habit, lu: lu?.id ?? null }
  const pose = apercu === null ? {} : { '--na-x': .2 + apercu * .2, '--na-rx': '3deg', '--na-ry': `${(apercu - 1.5) * 4}deg` }
  return (
    <Cadre carte={carte} rang={rang} agir={agir}>
      <span className={'na-plaque' + (lu ? ' na-plaque--lit' : '')} style={variables({ '--na-tournant': degradeTournant(parts), ...pose })}>
        <span className="na-fond"><FondCadran {...contexte} /></span>
        <strong className="na-nom">{(carte.genre === 'famille' || (carte.genre === 'ecran' && carte.nombre !== undefined)) && <Icone icone={carte.icone} />}<span>{insecable(carte.nom)}</span></strong>
        <span className={`na-lecture${lu ? ` na-${TEINTE_ETAT[lu.gravite]}` : ''}`} aria-live="polite">{lu && `${lu.nombre} ${insecable(enPhrase(lu.nom))}`}</span>
        <span className="na-anneau">
          <Anneau {...contexte} lire={lire} ouvrir={(m) => agir({ geste: 'alerte', valeur: m.id })} />
          {carte.nombre === undefined && carte.valeur === undefined ? <span className="na-signe"><Icone icone={carte.icone} /></span> : <Nombre carte={carte} />}
        </span>
        <span className="na-cote">
          {carte.genre !== 'famille' && <small>{insecable(carte.detail)}</small>}
          {(carte.genre === 'famille' || carte.genre === 'type') && <Etats morceaux={carte.morceaux} />}
        </span>
        <i className="na-cadre" />
      </span>
    </Cadre>
  )
}

// ---------------- Le billet ----------------

/** Les types de la carte, du plus gros au plus petit ; les derniers se reunissent quand la place manque. */
function Lignes({ carte, agir, lignes }: { carte: CarteAccueil, agir: (a: Action) => void, lignes: number }) {
  const types = [...carte.morceaux].sort((a, b) => b.nombre - a.nombre), vus = types.length > lignes ? types.slice(0, lignes - 1) : types, reste = types.slice(vus.length)
  return (
    <>
      {vus.map((m) => (
        <button key={m.id} type="button" className={`na-ligne na-${TEINTE_ETAT[m.gravite]}`} onClick={() => agir({ geste: 'alerte', valeur: m.id })}><i /><span>{insecable(m.nom)}</span><b>{m.nombre}</b></button>
      ))}
      {reste.length > 0 && <span className="na-ligne"><i /><span>{reste.length} autres types</span><b>{reste.reduce((s, m) => s + m.nombre, 0)}</b></span>}
    </>
  )
}

function Billet({ carte, rang, agir, apercu }: ProprietesCarte) {
  const [retourne, retourner] = useState(false)
  const auDos = retourne || apercu !== null
  const premier = etats(carte.morceaux)[0], chiffre = carte.nombre !== undefined || carte.valeur !== undefined, masque = (image: string) => ({ maskImage: image })
  const phrase = carte.genre === 'type' ? `${compte(carte.nombre ?? 0, 'dossier')} ${carte.repere}, ${carte.detail}` : carte.detail
  return (
    <div className={`${classes(carte)}${auDos ? ' na-carte--au-dos' : ''}`} style={variables(teinteDe(carte))} {...pencher(13)}>
      <div className="na-retournable">
        <button type="button" className="na-recto" inert={auDos} aria-label={`${carte.nom} : retourner la carte`} onClick={() => retourner(true)}>
          <i className="na-fleur" style={masque(fleur(rang))} />
          <i className="na-dessin" style={masque(decoupe(dessinDe(carte.icone)))} />
          <strong>{insecable(carte.nom)}</strong>
          <Nombre carte={carte} />
          <small>{chiffre && carte.genre !== 'mesure' && premier ? <><i className={`na-pastille na-${TEINTE_ETAT[premier[0]]}`} />{premier[1]} {NOM_ETAT[premier[0]]}</> : insecable(carte.detail)}</small>
        </button>
        {/* Un geste arrête l'aperçu. Garder le verso visé actif entre l'appui et le clic. */}
        <div className="na-verso" inert={!auDos} onPointerDown={() => retourner(true)} onFocus={() => retourner(true)}
             onClick={(e) => { if (e.target === e.currentTarget) retourner(false) }}>
          <button type="button" className="na-verso__titre" title="Retourner la carte" onClick={() => retourner(false)}>{insecable(carte.genre === 'type' || carte.genre === 'info' ? carte.repere : carte.nom)}</button>
          <div className="na-lignes">{carte.morceaux.length > 1 ? <Lignes carte={carte} agir={agir} lignes={4} /> : <p>{insecable(phrase)}</p>}</div>
          {carte.action && <button type="button" className="na-bouton" onClick={() => agir(carte.action!)}>{carte.faire}<Fleche /></button>}
        </div>
      </div>
    </div>
  )
}

/** L'accueil releve ses mesures chaque seconde : une carte dont rien n'a change n'est pas redessinee. */
export const Carte = memo(function Carte(p: ProprietesCarte) {
  const { matiere } = p.habit
  return (
    <div className={p.apercu !== null && matiere !== 'billet' ? 'na-case na-penche' : 'na-case'}>
      {matiere === 'billet' ? <Billet {...p} /> : <Cadran {...p} matiere={matiere} />}
      <Etoile carte={p.carte} agir={p.agir} />
    </div>
  )
}, (a, b) => a.habit === b.habit && a.rang === b.rang && a.agir === b.agir && a.apercu === b.apercu && JSON.stringify(a.carte) === JSON.stringify(b.carte))

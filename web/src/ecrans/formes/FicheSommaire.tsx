// LA FICHE EN « SOMMAIRE SOMBRE » (/draft du 11/12/2026, conv-2476 : Raphael a choisi la proposition 4 du tour 3, « Sommaire sombre »).
// A gauche, le sommaire des sections, habille comme le menu de gauche de RigV3 (jetons --rig-rail-*, rig-charte.css : panneau fonce en
// clair et en sombre, blanc dans « Violet pilules », comme le menu) ; chaque entree dit ses champs requis, ou le nombre de lignes lues
// de ses sous-listes ; son pied compte les sections et les champs requis, avec « Tout ouvrir » et « Tout fermer ». A droite, chaque
// section est une carte qui s'ouvre et se ferme (Sections, accordeon) : la premiere est ouverte, plusieurs peuvent l'etre ; fermee,
// une carte montre son resume. Un clic dans le sommaire ouvre la carte, la marque (point or) et y amene. Une carte qui porte un champ
// en rouge s'ouvre d'elle-meme : l'agent est amene au champ fautif (useErreurs), jamais cache derriere une carte fermee.
// Maquette : D:\AutoWinOS\.autowin-tmp\conv-2476\generer3.mjs (s4) ; preuve : FicheSommaire.test.tsx.

import { useEffect, useRef, useState } from 'react'
import type { MarcheEcranVue } from '../../plan/types'
import { Sections, champLu, type Accordeon, type Erreurs, type FicheVue, type Saisies } from './commun'

/** Les champs requis qu'un agent peut saisir dans la section : exiges, et modifiables (fiche lue) ; aucun en lecture. */
function requisDe(s: MarcheEcranVue, fiche: FicheVue | null, lecture: boolean): number {
  if (lecture) return 0
  return s.champs.filter((c) => c.obligatoire && c.type !== 'Tableau' && (!fiche || champLu(fiche, s.titre, c.libelle)?.modifiable === true)).length
}

/** Les sous-listes (Tableau) de la section lues avec la fiche. */
const listesLues = (s: MarcheEcranVue, fiche: FicheVue | null) =>
  s.champs.filter((c) => c.type === 'Tableau').map((c) => champLu(fiche, s.titre, c.libelle)).filter((l) => l !== undefined)

/** Ce qu'une carte fermee laisse lire : une section faite de sous-listes lues dit combien chacune a de lignes ; sinon, sa consigne. */
function resumeDe(s: MarcheEcranVue, fiche: FicheVue | null): string {
  const listes = s.champs.filter((c) => c.type === 'Tableau')
  if (!fiche || listes.length === 0 || listes.length !== s.champs.length) return s.consigne
  return listes.map((c) => `${c.libelle} : ${champLu(fiche, s.titre, c.libelle)?.lignes.length ?? 'non lu'}`).join(' · ')
}

const pluriel = (n: number, mot: string) => `${n} ${mot}${n > 1 ? 's' : ''}`

export function FicheSommaire({ sections, saisies, changer, lecture, fiche, erreurs }: {
  sections: MarcheEcranVue[]; saisies: Saisies; changer: (cle: string, valeur: string) => void; lecture: boolean
  fiche: FicheVue | null; erreurs: Erreurs
}) {
  const [ouvertes, poserOuvertes] = useState<ReadonlySet<string>>(() => new Set(sections.slice(0, 1).map((s) => s.titre)))
  const [active, poserActive] = useState<string | undefined>(sections[0]?.titre)
  // La carte ou amener l'agent apres un clic dans le sommaire (une fois ouverte, donc apres le rendu) ; tour : un second clic sur la meme.
  const [cible, poserCible] = useState<{ titre: string; tour: number } | null>(null)
  const racine = useRef<HTMLDivElement | null>(null)
  useEffect(() => {
    if (!cible) return
    const carte = [...racine.current?.querySelectorAll<HTMLElement>('section.rig-eg-carte') ?? []].find((e) => e.getAttribute('aria-label') === cible.titre)
    carte?.scrollIntoView?.({ block: 'start', behavior: 'smooth' })
    carte?.querySelector<HTMLElement>('.rig-eg-carte__tete')?.focus({ preventScroll: true })
  }, [cible])

  const enRouge = (titre: string) => Object.keys(erreurs).some((k) => k === titre || k.startsWith(`${titre} › `))
  const accordeon: Accordeon = {
    ouverte: (titre) => ouvertes.has(titre) || enRouge(titre),
    basculer: (titre) => {
      poserActive(titre)
      poserOuvertes((avant) => {
        const apres = new Set(avant)
        if (!apres.delete(titre)) apres.add(titre)
        return apres
      })
    },
    resume: (s) => resumeDe(s, fiche),
  }
  const aller = (titre: string) => {
    poserActive(titre)
    poserOuvertes((avant) => new Set(avant).add(titre))
    poserCible((avant) => ({ titre, tour: (avant?.tour ?? 0) + 1 }))
  }
  const requis = sections.reduce((n, s) => n + requisDe(s, fiche, lecture), 0)

  return (
    <div className="rig-eg-fiche" ref={racine}>
      <nav className="rig-eg-sommaire" aria-label="Sections de la fiche">
        <span className="rig-eg-sommaire__kicker">Sections</span>
        {sections.map((s) => {
          const r = requisDe(s, fiche, lecture)
          const lignes = listesLues(s, fiche).reduce((n, l) => n + l.lignes.length, 0)
          const compte = r > 0 ? `${r} requis` : lignes > 0 ? String(lignes) : null
          const estActive = active === s.titre
          return (
            <button key={s.titre} type="button" onClick={() => aller(s.titre)} aria-current={estActive ? 'true' : undefined}
                    className={`rig-eg-sommaire__entree${estActive ? ' rig-eg-sommaire__entree--active' : ''}${enRouge(s.titre) ? ' rig-eg-sommaire__entree--erreur' : ''}`}>
              <span className="rig-eg-sommaire__titre">{s.titre}</span>
              {compte !== null && (
                <span className="rig-eg-sommaire__compte" title={r > 0 ? pluriel(r, 'champ') + ' à remplir' : pluriel(lignes, 'ligne') + ' lue' + (lignes > 1 ? 's' : '')}>
                  {compte}
                </span>
              )}
            </button>
          )
        })}
        <div className="rig-eg-sommaire__pied">
          <div className="rig-eg-sommaire__gestes">
            <button type="button" onClick={() => poserOuvertes(new Set(sections.map((s) => s.titre)))}>Tout ouvrir</button>
            <button type="button" onClick={() => poserOuvertes(new Set())}>Tout fermer</button>
          </div>
          <span className="rig-eg-sommaire__bilan">
            {pluriel(sections.length, 'section')}{requis > 0 ? ` · ${pluriel(requis, 'champ')} requis` : ''}
          </span>
        </div>
      </nav>
      <Sections sections={sections} saisies={saisies} lecture={lecture} fiche={fiche} erreurs={erreurs} changer={changer} accordeon={accordeon} />
    </div>
  )
}

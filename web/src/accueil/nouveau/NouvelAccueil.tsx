// LE NOUVEL ACCUEIL (conv-2630, 16/12/2026) : la recherche sur toute la largeur, la grille de widgets de l'agent
// (Widgets.tsx, conv-2689), et un dock en bas (Dock.tsx) qui ouvre un ecran. Ni menu de gauche, ni grille de tuiles :
// l'ancien accueil les garde (composants/Accueil.tsx), un interrupteur des reglages passe de l'un a l'autre.
//
// Le contenu vient de Pont/NouvelAccueil.cs et Pont/WidgetsAccueil.cs ; chaque theme a ses couleurs (habits.ts) et son
// fond (../fond/).

import { useCallback, useEffect, useLayoutEffect, useRef, useState, type CSSProperties } from 'react'
import type { GestePlan, PaletteVue } from '../../plan/types'
import { AlertesAgent } from '../Chiffres'
import { demanderSignalement } from '../../composants/SignalementDefaut'
import { FondTheme } from '../FondTheme'
import { fondDe } from '../fond/themes'
import { IconeMenu } from '../IconeMenu'
import { Recherche } from '../Recherche'
import { RondProfil } from '../RondProfil'
import { arreter, type GesteAccueil, type NouvelAccueilVue, type VuePlanAccueil } from '../types'
import { Dock } from './Dock'
import { EnAttente } from './EnAttente'
import { habitDe } from './habits'
import type { Action } from './operations'
import { Reglages } from './Reglages'
import { useTailleTextes } from './tailleTextes'
import { BoutonsGrille, Menu, Sonnerie, useGrille, useMaintenant, useNote, Widgets } from './Widgets'

export interface ProprietesNouvelAccueil {
  vue: VuePlanAccueil
  nouveau: NouvelAccueilVue
  theme: string
  /** Un ecran ou un dossier est ouvert par-dessus : le fond ne se dessine plus. */
  couvert: boolean
  geste: GesteAccueil
  palette: PaletteVue | null
  plan?: GestePlan
  /** Le code de l'ecran des scanners et imprimantes, pour la boite a outils du dock. */
  ecranScanners?: string | undefined
}

export function NouvelAccueil({ vue: { entete, comptes, chiffres, menu }, nouveau, theme, couvert, geste, palette, plan, ecranScanners }: ProprietesNouvelAccueil) {
  const habit = habitDe(theme, nouveau.panneaux), grille = useGrille(nouveau, geste), note = useNote(nouveau, geste), maintenant = useMaintenant()
  const [taille, changerTaille] = useTailleTextes(nouveau.tailleTextes, geste), lettre = taille / 100
  // Le jeu d'icones que la souris essaie dans les reglages passe devant celui que l'agent a garde, sur toute la page : les
  // onglets et les vues le portent aussi. ThemeRig pose celui de l'agent, que l'essai rend en partant.
  const [essai, essayer] = useState<string | null>(null), garde = useRef(nouveau.icones)
  useLayoutEffect(() => { garde.current = nouveau.icones }, [nouveau.icones])
  useLayoutEffect(() => {
    if (essai === null) return
    const { dataset } = document.documentElement
    dataset.rigIcones = essai
    return () => { dataset.rigIcones = garde.current }
  }, [essai])

  // `agir` ne change jamais d'un rendu a l'autre : un widget dont rien n'a change ne se redessine pas.
  const gesteCourant = useRef(geste)
  useEffect(() => { gesteCourant.current = geste }, [geste])
  const agir = useCallback((a: Action) => gesteCourant.current(a.geste, a.valeur), [])

  // Si RIG restaure un dossier, la grille et la scene 3D peuvent attendre le premier
  // retour a l'accueil. Ensuite on les garde montees. Le rappel, lui, reste toujours actif.
  const [dejaAffiche, marquerAffiche] = useState(!couvert)
  if (!couvert && !dejaAffiche) marquerAffiche(true)

  return (
    <div className={`rig-na${habit.nuit ? ' rig-na--nuit' : ''}${habit.verre ? ' rig-na--verre' : ''}${fondDe(theme).matiere === 'tableau' ? ' rig-na--tableau' : ''}${couvert ? ' rig-na--couvert' : ''}`} style={{ ...habit.style, '--na-lettre': lettre } as CSSProperties}>
      {/* Une toile neuve par theme : le dessin precedent part avec la sienne. */}
      {dejaAffiche && <FondTheme key={theme} theme={theme} visible={!couvert} />}
      {dejaAffiche && <div className="na-page">
        <div className="na-tete">
          <Recherche geste={geste} palette={palette} {...(plan ? { plan } : {})} />
          <div className="na-resume">
            <EnAttente vue={nouveau} comptes={comptes} agir={agir} />
            {/* TRA-019 : l'ecran demande est interdit a l'agent ; le message de RIG v2. */}
            {menu.refus && <small className="na-refus" role="alert">{menu.refus}</small>}
            <div className="na-droite">
              <BoutonsGrille grille={grille} />
              <span className="na-outils">
                {/* TRA-018 : les alertes adressees a l'agent, sous une cloche qui compte les non lues (la marque de l'onglet de RIG v2). */}
                {chiffres.alertes && (
                  <Menu classe={'na-outil na-cloche' + (chiffres.alertes.niveau ? ' na-cloche--' + chiffres.alertes.niveau : '')}
                        titre={chiffres.alertes.nonLues > 0 ? `${chiffres.alertes.nonLues} alerte(s) non lue(s)` : 'Mes alertes'}
                        libelle={<><IconeMenu dessin="cloche" classe="na-icone" />{chiffres.alertes.nonLues > 0 && <em>{chiffres.alertes.nonLues}</em>}</>}>
                    {() => <AlertesAgent vue={chiffres.alertes!} geste={geste} />}
                  </Menu>
                )}
                {/* « Apparence » en toutes lettres, avec une palette (22/12/2026, conv-3082) : les curseurs seuls ne disaient pas ce qu'ils reglent. */}
                <button type="button" className={'na-outil na-outil--apparence' + (entete.panneauOuvert ? ' na-outil--ouvert' : '')} title="Thème, icônes, panneaux, taille des textes, ancien accueil"
                        aria-expanded={entete.panneauOuvert} onClick={() => geste('panneauTuiles')} onMouseDown={arreter}><IconeMenu dessin="palette" classe="na-icone" />Apparence</button>
                {entete.panneauOuvert && entete.panneau && <Reglages panneau={entete.panneau} taille={taille} changerTaille={changerTaille} icones={nouveau.icones} essai={essai} essayer={essayer} geste={geste} />}
                <button type="button" className="na-outil" title="Signaler un défaut à Amitel (Ctrl Maj D)" aria-label="Signaler un défaut" onClick={() => demanderSignalement()} onMouseDown={arreter}><IconeMenu dessin="drapeau" classe="na-icone" /></button>
                {entete.profil && <RondProfil profil={entete.profil} geste={geste} />}
              </span>
            </div>
          </div>
        </div>
        <main className="na-milieu"><Widgets vue={nouveau} grille={grille} note={note} maintenant={maintenant} lettre={lettre} agir={agir} /></main>
        <Dock vue={nouveau} interdites={menu.interdites} ecranScanners={ecranScanners} couvert={couvert} agir={agir} />
      </div>}
      <Sonnerie note={note} maintenant={maintenant} style={habit.style} />
    </div>
  )
}

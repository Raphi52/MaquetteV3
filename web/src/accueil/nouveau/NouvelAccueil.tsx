// LE NOUVEL ACCUEIL (conv-2630, 16/12/2026) : la recherche sur toute la largeur, la grille de widgets de l'agent
// (Widgets.tsx, conv-2689), et un dock en bas (Dock.tsx) qui ouvre un ecran. Ni menu de gauche, ni grille de tuiles :
// l'ancien accueil les garde (composants/Accueil.tsx), un interrupteur des reglages passe de l'un a l'autre.
//
// Le contenu vient de Pont/NouvelAccueil.cs et Pont/WidgetsAccueil.cs ; chaque theme a ses couleurs (habits.ts) et son
// fond (../fond/).

import { useCallback, useEffect, useRef, useState, type CSSProperties } from 'react'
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
import { useFondUni } from './fondUni'
import { habitDe } from './habits'
import type { Action } from './operations'
import { Reglages } from './Reglages'
import { useTaille } from './tailles'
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
  const fond = useFondUni(nouveau.fondUni, geste), habit = habitDe(theme, nouveau.panneaux, fond.couleur), grille = useGrille(nouveau, geste), note = useNote(nouveau, geste), maintenant = useMaintenant()
  const textes = useTaille('tailleTextes', nouveau.tailleTextes, geste), lettre = textes.valeur / 100
  const tailleIcones = useTaille('tailleIcones', nouveau.tailleIcones, geste), icone = tailleIcones.valeur / 100
  // Au-dela de 120 %, les cartes s'allongent avec ce qu'elles portent, et la grille defile.
  const ampleur = 1 + .4 * (Math.max(0, lettre - 1.2) + Math.max(0, icone - 1.2))

  // `agir` ne change jamais d'un rendu a l'autre : un widget dont rien n'a change ne se redessine pas.
  const gesteCourant = useRef(geste)
  useEffect(() => { gesteCourant.current = geste }, [geste])
  const agir = useCallback((a: Action) => gesteCourant.current(a.geste, a.valeur), [])

  // Si RIG restaure un dossier, la grille et la scene 3D peuvent attendre le premier
  // retour a l'accueil. Ensuite on les garde montees. Le rappel, lui, reste toujours actif.
  const [dejaAffiche, marquerAffiche] = useState(!couvert)
  if (!couvert && !dejaAffiche) marquerAffiche(true)

  return (
    <div className={`rig-na${habit.nuit ? ' rig-na--nuit' : ''}${habit.verre ? ' rig-na--verre' : ''}${!fond.couleur && fondDe(theme).matiere === 'tableau' ? ' rig-na--tableau' : ''}${couvert ? ' rig-na--couvert' : ''}`} style={{ ...habit.style, '--na-lettre': lettre, '--na-icones': icone } as CSSProperties}>
      {/* Un fond uni : la couleur du voile, sans toile. Sinon une toile neuve par theme : le dessin precedent part avec la sienne. */}
      {dejaAffiche && !fond.couleur && <FondTheme key={theme} theme={theme} visible={!couvert} />}
      {dejaAffiche && <div className="na-page">
        <div className="na-tete">
          <Recherche geste={geste} palette={palette} {...(plan ? { plan } : {})} />
          <div className="na-resume">
            <EnAttente vue={nouveau} comptes={comptes} agir={agir} />
            {/* TRA-019 : l'ecran demande est interdit a l'agent ; le message de RIG v2. */}
            {menu.refus && <small className="na-refus" role="alert">{menu.refus}</small>}
            <div className="na-droite">
              <BoutonsGrille grille={grille} lettre={lettre} />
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
                <button type="button" className={'na-outil na-outil--apparence' + (entete.panneauOuvert ? ' na-outil--ouvert' : '')} title="Thème, fond uni, icônes, panneaux, taille des textes et des icônes, ancien accueil"
                        aria-expanded={entete.panneauOuvert} onClick={() => geste('panneauTuiles')} onMouseDown={arreter}><IconeMenu dessin="palette" classe="na-icone" />Apparence</button>
                {entete.panneauOuvert && entete.panneau && <Reglages panneau={entete.panneau} fond={fond} textes={textes} tailleIcones={tailleIcones} icones={nouveau.icones} geste={geste} />}
                <button type="button" className="na-outil" title="Signaler un défaut à Amitel (Ctrl Maj D)" aria-label="Signaler un défaut" onClick={() => demanderSignalement()} onMouseDown={arreter}><IconeMenu dessin="drapeau" classe="na-icone" /></button>
                {entete.profil && <RondProfil profil={entete.profil} geste={geste} />}
              </span>
            </div>
          </div>
        </div>
        <main className={'na-milieu' + (ampleur > 1 ? ' na-milieu--ample' : '')} style={{ '--na-ampleur': ampleur } as CSSProperties}><Widgets vue={nouveau} grille={grille} note={note} maintenant={maintenant} lettre={lettre} icone={icone} agir={agir} /></main>
        <Dock vue={nouveau} interdites={menu.interdites} ecranScanners={ecranScanners} couvert={couvert} lettre={lettre} icone={icone} agir={agir} />
      </div>}
      <Sonnerie note={note} maintenant={maintenant} style={habit.style} />
    </div>
  )
}

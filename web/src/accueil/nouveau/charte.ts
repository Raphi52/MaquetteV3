// LA CHARTE DES TABLEAUX VIVANTS (conv-2681) : les couleurs de TOUTE l'application pour un thème à tableau, calculées
// depuis sa palette (habits.ts). Les neuf premiers thèmes ont leur bloc écrit à la main dans wwwroot/rig-charte.css ;
// les vingt suivants y sont posés par « npm run charte », entre deux repères. charte.test.ts refuse un bloc périmé et
// tests/CharteCheck mesure chaque contraste, comme pour les autres. Ce fichier n'entre pas dans l'application.

import { clarte, contraste, lisible, meler, PALETTES, rvb, type Palette } from './habits'
import { FONDS } from '../fond/themes'

export const DEBUT = '/* ---- tableaux vivants : début (npm run charte) ---- */', FIN = '/* ---- tableaux vivants : fin ---- */'
export const TABLEAUX = Object.keys(FONDS).filter((theme) => FONDS[theme]!.matiere === 'tableau')

const voiler = (teinte: string, force: number) => `rgba(${rvb(teinte).join(', ')}, ${String(force).replace(/^0/, '')})`
/** La clarté perçue (L* CIELAB) : celle dont CharteCheck se sert pour qu'un panneau se détache d'une page sombre. */
const clartePercue = (teinte: string) => { const y = clarte(teinte); return y > 216 / 24389 ? 116 * Math.cbrt(y) - 16 : y * 24389 / 27 }
function assombrir(teinte: string, convient: (c: string) => boolean): string {
  for (let part = 0; part < 1; part += .04) { const c = meler(teinte, '#000000', part); if (convient(c)) return c }
  return '#000000'
}
/** La même teinte, assombrie jusqu'à porter un texte blanc. */
const porteBlanc = (teinte: string) => lisible(teinte, '#FFFFFF', '#000000', 4.6)
const degrade = (angle: number, ...arrets: string[]) => `linear-gradient(${angle}deg, ${arrets.join(', ')})`

/** Le fond de page d'un thème : celui que la fenêtre Windows peint aussi (ThemesRig, AccueilEtat.cs). */
export const fondDePage = (p: Palette) => (p.nuit ? meler(p.surface, '#000000', .22) : meler('#FFFFFF', '#' + p.voile.map((v) => v.toString(16).padStart(2, '0')).join(''), .92)).toUpperCase()

/** Tous les jetons d'un thème, dans l'ordre des blocs écrits à la main. */
export function jetons(p: Palette): Record<string, string> {
  const fond = fondDePage(p), nuit = Boolean(p.nuit), [rcs, jud, surv, compta] = p.domaines, [sombre, eclat, moyen] = p.metal
  const accent = lisible(p.accent, nuit ? p.surface : fond, p.texte, 4.8), second = lisible(p.second, nuit ? p.surface : fond, p.texte, 4.7)
  // Le menu de gauche de l'ancien accueil : le corps du theme, assez sombre pour porter du blanc ; la nuit, plus sombre que la page.
  const corps = nuit ? meler(p.corps[1], fond, .18) : p.corps[0]
  const haut = assombrir(corps, (c) => contraste(c, '#FFFFFF') >= 9 && (!nuit || clartePercue(fond) - clartePercue(c) >= 5.2))
  const bas = assombrir(p.corps[1], (c) => clarte(c) <= clarte(haut))
  // L'element actif prend le metal du theme ; le jour, un metal trop pale se fonce : les ecrans l'ecrivent aussi en texte,
  // mele pour moitie a celui de la page.
  let or = moyen
  for (let part = 0; !nuit && part <= 1 && contraste(meler(p.texte, or, .45), fond) < 4.8; part += .1) or = meler(moyen, sombre, part)
  const aplats = nuit ? [meler(p.corps[0], '#FFFFFF', .06), meler(jud, '#000000', .58), meler(surv, '#000000', .58)] : [p.corps[0], jud, surv]
  const tuile = (teinte: string) => { const c = porteBlanc(teinte); return degrade(135, meler(c, '#000000', .30), c) }
  return {
    fond, 'fond-2': nuit ? voiler(eclat, .05) : meler(fond, p.accent, .07),
    zebre: voiler(nuit ? eclat : p.texte, nuit ? .03 : .035), 'survol-ligne': voiler(p.accent, .1),
    surface: p.surface, champ: nuit ? meler(fond, '#000000', .25) : '#FFFFFF',
    bord: voiler(nuit ? eclat : p.texte, .13), 'bord-faible': voiler(nuit ? eclat : p.texte, .07),
    texte: p.texte, 'texte-2': meler(p.texte, second, .55), 'texte-3': second,
    ombre: nuit ? '0 1px 2px rgba(0, 0, 0, .50), 0 10px 26px rgba(0, 0, 0, .38)' : `0 1px 3px ${voiler(p.corps[1], .1)}, 0 10px 26px ${voiler(p.corps[1], .11)}`,
    'ombre-saisie': nuit ? '0 2px 6px rgba(0, 0, 0, .60), 0 22px 48px rgba(0, 0, 0, .50)' : `0 3px 8px ${voiler(p.corps[1], .16)}, 0 26px 56px ${voiler(p.corps[1], .22)}`,
    alerte: nuit ? '#F5B912' : '#C2410C', erreur: nuit ? '#F04438' : '#D92D20', focus: accent, accent,
    // Les degrades de STATUT gardent leur sens d'un theme a l'autre.
    'grad-action': degrade(90, '#1D4ED8', '#3B82F6'), 'grad-attente': degrade(90, '#475569', '#8494A8'),
    'grad-alerte': degrade(90, '#C2410C', '#F5A609'), 'grad-ok': degrade(90, '#047857', '#10B981'),
    'grad-marque': degrade(90, bas, `${moyen} 55%`, eclat), 'bascule-allumee': degrade(90, moyen, `${sombre} 55%`, meler(sombre, p.corps[0], .55)),
    or, 'or-clair': eclat, 'or-texte': lisible(p.corps[1], or, '#000000', 7), 'or-halo': nuit ? moyen : p.accent,
    rail: degrade(180, haut, bas), 'rail-bord': 'transparent', 'rail-texte': '#FFFFFF', 'rail-texte-2': meler('#FFFFFF', moyen, .16),
    'rail-texte-3': lisible(meler('#FFFFFF', moyen, .45), haut, '#FFFFFF', 5.2), 'rail-voile': voiler(eclat, .08), 'rail-trait': voiler(eclat, .16), 'rail-trait-faible': voiler(eclat, .09),
    'rail-melange': '#FFFFFF',
    'rail-ombre': nuit ? `inset 0 0 0 1px ${voiler(eclat, .12)}, 0 8px 22px rgba(0, 0, 0, .45)` : `0 8px 22px ${voiler(p.corps[1], .26)}, 0 1px 4px ${voiler(p.corps[1], .18)}`,
    'rail-marge': '12px', 'rail-rayon': '14px',
    'verbe-ouvrir': nuit ? rcs : or, 'verbe-trouver': jud, 'verbe-modifier': '#BDB24A', 'verbe-surveiller': surv, 'verbe-terminer': nuit ? '#8E8A90' : '#8B8790',
    'verbe-facturer': compta, 'verbe-configurer': nuit ? '#B79CF0' : '#9C7BC9',
    'palier-vide': nuit ? '#7CC79A' : '#3C8F63', 'palier-bas': jud, 'palier-moyen': p.reprendre, 'palier-haut': p.relancer,
    'chiffre-1': tuile(aplats[0]!), 'chiffre-2': tuile(aplats[1]!), 'chiffre-3': tuile(aplats[2]!),
    ...Object.fromEntries([1, 2, 3, 4].map((i) => [`chiffre-${i}-bord`, nuit ? voiler(eclat, .16) : 'transparent'])),
    'chiffre-texte': '#FFFFFF', 'chiffre-valeur': '#FFFFFF', 'chiffre-rond': 'rgba(255, 255, 255, .18)', 'chiffre-rond-bord': 'rgba(255, 255, 255, .55)',
    ...Object.fromEntries([1, 2, 3, 4].map((i) => [`chiffre-${i}-icone`, '#FFFFFF'])),
    'chiffre-4': degrade(135, '#4A4A52', '#6A6A74'),
    profil: degrade(135, moyen, sombre), 'profil-texte': lisible(p.corps[1], sombre, '#000000', 4.6),
  }
}

/** Les jetons d'un tableau vivant, et sa peinture : celle que l'accueil anime, posee fixe derriere un ecran (Commandes web). */
const jetonsDuTableau = (theme: string) => ({ ...jetons(PALETTES[theme]!), peinture: `url("fonds/${theme}.webp")` })
const bloc = (theme: string) => `[data-rig-theme="${theme}"] {\n${Object.entries(jetonsDuTableau(theme)).map(([nom, valeur]) => `  --rig-${nom}: ${valeur};\n`).join('')}}`

/** La section de rig-charte.css, repères compris. */
export function section(): string {
  const jour = TABLEAUX.filter((t) => !PALETTES[t]!.nuit)
  return `${DEBUT}\n${jour.map((t) => `html:has([data-rig-theme="${t}"])`).join(',\n')} { color-scheme: light; }\n\n${TABLEAUX.map(bloc).join('\n\n')}\n${FIN}`
}

// L'HABIT DE « MODÈLES DE COURRIERS » (« Le dock », choisi par l'utilisateur dans conv-3082, 22/12/2026) : l'accueil, appliqué aux courriers. La
// recherche en haut, la lettre au milieu entre des cartes à objet, les dix familles dans la barre du bas, le tout sur le fond du thème.
//
// UNE UNITÉ, --mc-u, comme --na-u à l'accueil : la page garde ses proportions d'une petite fenêtre à un grand écran, et la lettre prend la place
// que les cartes laissent. Les couleurs sont les jetons du panneau (web/README.md, « Habit des écrans ») ; seul le liseré vient du métal du thème
// (--na-metal-3, accueil/nouveau/habits.ts), posé à la place du filet de la portée. La feuille, elle, a ses propres règles (page.ts).
//
// JAMAIS DE CONTENEUR DE TAILLE (container-type, cqw, cqh) AUTOUR DE LA LETTRE : l'unité vient de la fenêtre. page.ts mesure la feuille ligne à
// ligne, et un conteneur recalcule tous ses styles à chaque mesure. Mesuré le 22/12/2026 : ouvrir une lettre figeait la page 5,8 s (20 s dans
// l'application, bureau caché) contre 0,16 s sans lui. habit.test.ts le refuse.
//
// L'IMPRESSION : la feuille à imprimer est hors de l'application (enfant direct de <body>, voir le portail de l'écran) et ne sort que pendant une
// impression demandée ICI (classe rig-mc-imprime sur <body>) : une impression lancée par un autre écran, cet onglet ouvert, ne sort pas ce
// courrier. Le reste du temps elle est mise en page hors de la vue : display:none empêcherait de la mesurer. Sa page nommée ne change pas les
// pages des autres impressions.

/** Tant d'unités. */
const u = (n: number) => `calc(var(--mc-u) * ${n})`
/** Un texte de tant d'unités, jamais sous 13 px : dans une petite fenêtre l'unité descend à 12 px (« La coulée nette », plan-3f307c79). */
const t = (n: number) => `max(13px, calc(var(--mc-u) * ${n}))`

export const Habit = `
/* ---------- la page ---------- */
.rig-proc__corps.rig-mc { display: block; margin: 0; padding: 0; overflow: visible; }
.rig-mc-fond { position: fixed; inset: 0; z-index: -1; pointer-events: none; }
/* Le haut du fond s'assombrit sous Jarvitel et les onglets, comme à l'accueil. */
.rig-mc-fond::after { content: ""; position: absolute; inset: 0 0 auto; height: calc(var(--rig-bandeau-h, 39px) + 110px);
  background: linear-gradient(rgba(var(--na-voile), .3), rgba(var(--na-voile), .55) var(--rig-bandeau-h, 39px), rgba(var(--na-voile), 0)); }
/* Le fond monte sous le bandeau : la trame et le reflet posés sur les autres écrans y feraient une couture. */
.rig-proc:has(> .rig-mc)::after { content: none; }
.rig-mc-page { --mc-haut: calc(100vh - var(--rig-bandeau-h, 39px)); --mc-u: max(12px, min(100vw / 72, var(--mc-haut) / 40.5, 26px)); position: relative; box-sizing: border-box; display: grid; width: 100%; height: 100%;
  grid-template: ${u(3)} auto minmax(0, 1fr) ${u(6.3)} / ${u(16.6)} minmax(0, 1fr) ${u(16.6)}; gap: ${u(.75)} ${u(1.1)}; padding: ${u(.4)} ${u(1.6)} ${u(.7)};
  overflow: hidden; font: 400 ${t(.86)}/1.32 "Segoe UI Variable Text", "Segoe UI", system-ui, sans-serif; color: var(--rig-texte); }
.rig-mc-page h3 { margin: 0; font-size: ${t(.98)}; font-weight: 640; line-height: 1.25; white-space: nowrap; color: var(--rig-accent); }
.rig-mc-page h3 i { display: inline-block; margin-left: ${u(.15)}; padding: 0 ${u(.5)}; border-radius: 999px; font-size: ${t(.82)}; font-style: normal; font-variant-numeric: tabular-nums;
  color: var(--rig-texte); background: color-mix(in srgb, var(--rig-texte) 11%, transparent); }
.rig-mc-page small, .rig-mc-aide { margin: 0; font-size: ${t(.78)}; color: var(--rig-texte-2); }

/* Les panneaux, peints par la portée, à peine teintés de l'accent, comme les cartes de l'accueil ; un panneau noir le reste. En Verre, ce qui
   s'ouvre par-dessus la lettre est presque plein. */
.rig-mc-page .rig-panneau { position: relative; border-radius: ${u(1.2)};
  --rig-panneau-fond: color-mix(in srgb, color-mix(in srgb, var(--rig-surface) 96%, var(--rig-accent)) var(--rig-panneau-part), transparent);
  --rig-panneau-filet: inset 0 0 0 ${u(.1)} var(--na-metal-3); }
[data-rig-panneaux="sombre"] .rig-mc-page .rig-panneau { --rig-panneau-fond: var(--rig-surface); }

/* Un objet du jeu d'icônes, de --t unités ; son image déborde d'un cinquième, pour son ombre (outils/decouper-objets.py). */
.rig-mc-objet { display: block; flex: none; width: calc(var(--mc-u) * var(--t, 3) * 1.2); height: calc(var(--mc-u) * var(--t, 3) * 1.2); margin: calc(var(--mc-u) * var(--t, 3) * -.1);
  transition: transform .32s cubic-bezier(.3, 1.9, .5, 1); }

/* ---------- la recherche et la lettre ouverte ---------- */
.rig-mc-recherche { position: relative; grid-column: 1 / -1; z-index: 12; }
.rig-mc-champ { display: flex; align-items: center; gap: ${u(1)}; box-sizing: border-box; height: 100%; padding: 0 ${u(1.3)}; }
.rig-mc-page .rig-mc-champ { border-radius: ${u(1.5)}; }
.rig-mc-recherche label { display: flex; flex: 1 1 0; align-items: center; gap: ${u(.7)}; min-width: 0; color: var(--rig-accent); }
.rig-mc-recherche label svg { flex: none; width: ${u(1.25)}; height: ${u(1.25)}; fill: none; stroke: currentColor; stroke-width: 2; stroke-linecap: round; }
.rig-mc-recherche input { flex: 1; min-width: 0; padding: ${u(.4)} 0; border: 0; outline: 0; background: none; font: inherit; font-size: ${t(1.04)}; color: var(--rig-texte); }
.rig-mc-recherche input::placeholder { color: var(--rig-texte-2); opacity: 1; }
.rig-mc-recherche input::-webkit-search-cancel-button { appearance: none; width: ${u(1)}; height: ${u(1)}; cursor: pointer; background: var(--rig-texte-2);
  mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 20 20'%3E%3Cpath d='M4 4l12 12M16 4L4 16' stroke='black' stroke-width='2.4' stroke-linecap='round'/%3E%3C/svg%3E") center / contain no-repeat; }
.rig-mc-page .rig-mc-champ:has(input:focus-visible) { --rig-panneau-filet: inset 0 0 0 ${u(.16)} var(--rig-accent); }
.rig-mc-ouverte { --t: 2.1; display: flex; align-items: center; gap: ${u(.55)}; min-width: 0; max-width: 58%; }
.rig-mc-ouverte > :is(b, small) { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.rig-mc-ouverte > b { font-size: ${t(1.04)}; font-weight: 660; }
.rig-mc-ouverte > b::first-letter, .rig-mc-ligne b::first-letter { text-transform: uppercase; }

/* ---------- les cartes ---------- */
.rig-mc-colonne { grid-row: 2 / 4; display: flex; flex-direction: column; gap: ${u(.75)}; min-height: 0; }
.rig-mc-colonne--droite { grid-column: 3; }
.rig-mc-carte { display: flex; flex: 1 1 0; flex-direction: column; min-height: 0; padding: ${u(.45)} ${u(.55)} ${u(.55)}; }
.rig-mc-modeles { flex-grow: 1.75; }
.rig-mc-carte__tete { --t: 3.5; display: flex; flex: none; align-items: center; gap: ${u(.75)}; padding-bottom: ${u(.3)}; }
.rig-mc-carte__tete > div { min-width: 0; }
.rig-mc-carte__tete small { display: block; }
.rig-mc-defile { flex: 1 1 auto; min-height: 0; overflow: auto; scrollbar-width: thin; scrollbar-color: transparent transparent; }
.rig-mc-defile:is(:hover, :focus-within) { scrollbar-color: color-mix(in srgb, var(--rig-texte) 32%, transparent) transparent; }
/* Une ligne coupée par le bas de sa carte s'efface. */
.rig-mc-carte > .rig-mc-defile { mask: linear-gradient(#000 calc(100% - ${u(.9)}), transparent); }
.rig-mc-liste { display: grid; gap: ${u(.1)}; margin: 0; padding: 0; list-style: none; }
.rig-mc-liste > li { min-width: 0; }
.rig-mc-ligne { display: grid; gap: ${u(.05)}; box-sizing: border-box; width: 100%; padding: ${u(.32)} ${u(.65)}; border: 0; border-radius: ${u(.6)}; background: none;
  color: var(--rig-texte); font: inherit; text-align: left; cursor: pointer; transition: background .15s; }
.rig-mc-ligne:hover { background: color-mix(in srgb, var(--rig-accent) 9%, transparent); }
.rig-mc-ligne[aria-current="true"] { background: color-mix(in srgb, var(--rig-accent) 13%, transparent); box-shadow: inset ${u(.2)} 0 0 var(--rig-accent); }
.rig-mc-ligne :is(b, .rig-mc-aide) { display: block; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.rig-mc-ligne b { font-size: ${t(.9)}; font-weight: 640; }
.rig-mc-ligne__tete { display: flex; align-items: center; justify-content: space-between; gap: ${u(.5)}; min-width: 0; }
.rig-mc-page .rig-etat { flex: none; padding: 0 ${u(.45)}; font-size: ${t(.74)}; }
.rig-mc-probleme { font-size: ${t(.78)}; color: var(--rig-erreur); }
.rig-mc-version { display: grid; grid-template-columns: minmax(0, 1fr) auto; align-items: center; gap: 0 ${u(.5)}; padding: ${u(.3)} ${u(.65)}; }
.rig-mc-version > :last-child:not(:first-child) { grid-area: 1 / 2; }
.rig-mc-version > .rig-mc-aide { grid-column: 1 / -1; }
.rig-mc-lien { padding: ${u(.1)} ${u(.5)}; border: 0; border-radius: 999px; background: none; color: var(--rig-accent); font: inherit; font-weight: 640; cursor: pointer; }
.rig-mc-lien:hover { background: color-mix(in srgb, var(--rig-accent) 12%, transparent); }
.rig-mc-bilan { display: flex; justify-content: space-around; margin: 0 0 ${u(.25)}; color: var(--rig-texte-2); }
.rig-mc-bilan b { margin-right: ${u(.2)}; font: 680 ${u(1.9)}/1.1 "Segoe UI Variable Display", "Segoe UI", system-ui, sans-serif; font-variant-numeric: tabular-nums; color: var(--rig-texte); }
.rig-mc-bilan .rig-mc-bilan--revoir b { color: var(--rig-erreur); }
.rig-mc-essayer { flex: none; margin: ${u(.4)} ${u(.4)} ${u(.1)}; padding: ${u(.42)} ${u(.8)}; border: 0; border-radius: 999px; background: none; color: var(--rig-accent);
  box-shadow: inset 0 0 0 1.5px var(--rig-accent); font: inherit; font-weight: 640; cursor: pointer; transition: background .15s; }
.rig-mc-essayer:hover:not(:disabled) { background: color-mix(in srgb, var(--rig-accent) 12%, transparent); }
.rig-mc-essayer:disabled { opacity: .5; cursor: default; }
.rig-mc-vide { padding: ${u(.3)} ${u(.65)}; }

/* ---------- les gestes : un objet et son nom ---------- */
.rig-mc-gestes { --t: 3.3; flex: none; flex-direction: row; align-items: center; justify-content: space-around; padding-block: ${u(.75)} ${u(.65)}; }
.rig-mc-geste { position: relative; display: flex; flex-direction: column; align-items: center; gap: ${u(.12)}; padding: 0 ${u(.25)}; border: 0; background: none; color: var(--rig-texte);
  font: inherit; font-size: ${t(.8)}; line-height: 1.15; white-space: nowrap; cursor: pointer; transition: opacity .2s; }
.rig-mc-geste:hover:not(:disabled) .rig-mc-objet { transform: translateY(${u(-.25)}) scale(1.15); }
.rig-mc-geste:active:not(:disabled) .rig-mc-objet { transform: scale(.93); }
.rig-mc-geste:disabled { opacity: .42; cursor: default; }
.rig-mc-geste:disabled .rig-mc-objet { filter: saturate(.25); }
.rig-mc-geste[aria-pressed="true"], .rig-mc-geste--pret { font-weight: 700; color: var(--rig-accent); }
.rig-mc-geste[aria-pressed="true"]::after { content: ""; position: absolute; bottom: ${u(-.3)}; width: ${u(1.5)}; height: ${u(.18)}; border-radius: 999px; background: var(--rig-accent); }
.rig-mc-outils { --t: 1.9; grid-area: 2 / 2; z-index: 5; display: flex; align-items: center; justify-content: space-between; gap: ${u(.4)}; min-height: ${u(3.7)}; box-sizing: border-box; padding: ${u(.3)} ${u(.8)}; }
.rig-mc-formes { display: flex; align-items: center; gap: ${u(.1)}; }
.rig-mc-formes s { width: 1px; height: ${u(1.5)}; margin: 0 ${u(.25)}; background: color-mix(in srgb, var(--rig-texte) 16%, transparent); }
.rig-mc-forme { min-width: ${u(1.75)}; height: ${u(1.75)}; padding: 0 ${u(.3)}; border: 0; border-radius: ${u(.5)}; background: none; color: var(--rig-texte); font: inherit; font-size: ${t(.98)}; cursor: pointer; transition: background .15s; }
.rig-mc-forme:hover:not(:disabled) { background: color-mix(in srgb, var(--rig-accent) 10%, transparent); }
.rig-mc-forme[aria-pressed="true"] { color: var(--rig-accent); background: color-mix(in srgb, var(--rig-accent) 15%, transparent); }
.rig-mc-forme:disabled { opacity: .38; cursor: default; }
.rig-mc-actions { display: flex; align-items: flex-end; gap: ${u(.55)}; }

/* ---------- la lettre : une vraie feuille, qui passe sous la barre du bas ---------- */
.rig-mc-lettre { position: relative; grid-area: 3 / 2 / 5 / 3; display: flex; flex-direction: column; min-width: 0; min-height: 0; margin-bottom: ${u(-.7)}; }
/* La zone qui défile déborde sur les écarts : l'ombre de la feuille y tient sans être coupée. */
.rig-mc-lettre > .rig-mc-defile { margin: ${u(-.4)} ${u(-1.1)} 0; padding: ${u(.4)} ${u(1.1)} 0; mask: linear-gradient(#000 calc(100% - ${u(7.4)}), transparent calc(100% - ${u(1.2)})); }
.rig-mc-scene { display: flex; justify-content: center; padding: ${u(.15)} ${u(.6)} ${u(9)}; }
.rig-mc-scene[hidden] { display: none; }
.rig-mc-echelle { position: relative; flex: none; background: #fff; box-shadow: 0 ${u(.1)} ${u(.3)} rgba(var(--na-ombre), .25), 0 ${u(.7)} ${u(1.5)} rgba(var(--na-ombre), .36); animation: rig-mc-neuve .55s cubic-bezier(.2, .9, .25, 1); }
.rig-mc-hote { transform-origin: 0 0; --rv-accent: var(--rig-accent); --rv-erreur: var(--rig-erreur); }
/* Le reflet qui passe sur la feuille quand elle devient la lettre finale ou un PDF. */
.rig-mc-reflet { position: absolute; inset: 0; z-index: 2; pointer-events: none; background: linear-gradient(105deg, transparent 40%, color-mix(in srgb, var(--na-metal-2) 88%, transparent) 50%, transparent 60%) 120% 0 / 260% 100% no-repeat; animation: rig-mc-reflet .9s forwards; }
@keyframes rig-mc-neuve { from { transform: translateY(${u(2.6)}) rotate(1.1deg) scale(.96); opacity: 0; } }
@keyframes rig-mc-reflet { to { background-position: -40% 0; } }
@keyframes rig-mc-volet { from { transform: translateY(${u(1.3)}) scale(.965); opacity: 0; } }
@keyframes rig-mc-arriver { from { transform: translateY(${u(.9)}); opacity: 0; } }

/* Ce que l'écran dit, au-dessus de la barre du bas ; ce qu'il demande, en haut de la lettre. */
.rig-mc-dit { position: absolute; left: 50%; bottom: ${u(7.8)}; z-index: 7; display: flex; align-items: center; gap: ${u(.8)}; width: max-content; max-width: calc(100% - ${u(1)}); box-sizing: border-box; padding: ${u(.5)} ${u(1.1)};
  border-radius: ${u(1.2)}; color: var(--rig-surface); background: var(--rig-texte); box-shadow: 0 ${u(.5)} ${u(1.4)} rgba(var(--na-ombre), .4); font-weight: 600; transform: translateX(-50%); }
.rig-mc-dit button { flex: none; padding: 0 ${u(.2)}; border: 0; background: none; color: inherit; font: inherit; opacity: .75; cursor: pointer; }
.rig-mc-dit button:hover { opacity: 1; }
/* fix-ok: la fenetre se bornait a 60 % de l'ecran, pas a la place libre : son bas passait sous le bandeau des familles. Elle s'arrete
   ou s'arrete le message (.rig-mc-dit), et au-dessus de lui quand il est la. */
.rig-mc-dialogues { position: absolute; inset: 0 0 ${u(7.8)}; z-index: 6; display: flex; flex-direction: column; gap: ${u(.6)}; pointer-events: none; }
.rig-mc-lettre:has(> .rig-mc-dit) > .rig-mc-dialogues { bottom: ${u(11.8)}; }
.rig-mc-dialogue { display: grid; gap: ${u(.55)}; flex: 0 1 auto; overflow: auto; pointer-events: auto; padding: ${u(.9)} ${u(1.1)} 0; animation: rig-mc-volet .3s cubic-bezier(.2, 1.2, .4, 1); }
/* Ses blocs defilent, ses boutons restent en vue : « Creer le courrier » passait sous le bas de la fenetre des 1500 x 900 (31/12/2026). */
.rig-mc-dialogue > .rig-zone__actions { position: sticky; bottom: ${u(.14)}; z-index: 4; display: flex; flex-wrap: wrap; gap: ${u(.5)}; padding: ${u(.45)} 0 ${u(.66)}; margin-bottom: ${u(.14)}; background: linear-gradient(var(--rig-panneau-fond, var(--rig-surface)) 0 0), var(--rig-surface); }
/* La suite d'un choix trop long s'aligne sous son texte, pas sous sa pastille. */
.rig-mc-dialogue label:has(> input[type="radio"]) { padding-left: 1.7em; text-indent: -1.7em; }
.rig-mc-page .rig-mc-dialogue { --rig-panneau-filet: inset 0 0 0 ${u(.14)} var(--rig-accent); }
.rig-mc-dialogue fieldset { display: grid; gap: ${u(.3)}; margin: 0; padding: 0; border: 0; }
.rig-mc-page .rig-mc-dialogue .rig-bouton { padding: ${u(.38)} ${u(.95)}; font-size: ${t(.84)}; }
.rig-mc-dialogue legend { padding: 0; margin-bottom: ${u(.3)}; }

/* ---------- les volets : une famille au-dessus de la barre, les modèles trouvés sous la recherche ---------- */
.rig-mc-volet { position: absolute; z-index: 10; display: flex; flex-direction: column; box-sizing: border-box; padding: ${u(.8)}; animation: rig-mc-volet .3s cubic-bezier(.2, 1.2, .4, 1); }
.rig-mc-page .rig-mc-volet { position: absolute; }
[data-rig-panneaux="verre"] .rig-mc-page :is(.rig-mc-volet, .rig-mc-dialogue) { --rig-panneau-part: 97%; }
.rig-mc-volet h3 { flex: none; padding: 0 ${u(.4)} ${u(.4)}; }
.rig-mc-trouves { left: 0; top: calc(100% + ${u(.4)}); width: ${u(34)}; max-height: calc(var(--mc-haut) * .74); }
.rig-mc-volet .rig-mc-ligne:has(u) { grid-template-columns: minmax(0, 1fr) ${u(5)}; align-items: center; column-gap: ${u(.8)}; }
.rig-mc-ligne u { grid-area: 1 / 2 / 3 / 3; height: ${u(.42)}; border-radius: 999px; text-decoration: none; background: linear-gradient(90deg, var(--na-metal-1), var(--na-metal-3)) 0 0 no-repeat, color-mix(in srgb, var(--rig-texte) 9%, transparent); }

/* ---------- la barre du bas ---------- */
.rig-mc-barre { position: relative; grid-area: 4 / 1 / 5 / -1; z-index: 9; margin: 0 ${u(2.4)}; }
.rig-mc-barre > .rig-mc-volet { bottom: calc(100% + ${u(1.3)}); width: ${u(29)}; max-height: min(${u(24)}, var(--mc-haut) * .66); transform-origin: var(--mc-bec, 50%) 100%; }
.rig-mc-dock { --t: 3.9; display: flex; height: 100%; padding: 0 ${u(1.4)}; }
.rig-mc-page .rig-mc-dock { border-radius: ${u(3.1)}; }
.rig-mc-famille { position: relative; display: flex; flex: 1 1 0; flex-direction: column; align-items: center; min-width: 0; padding: 0; border: 0; background: none; color: var(--rig-texte);
  font: inherit; font-size: ${t(.82)}; line-height: 1.05; text-align: center; cursor: pointer; }
.rig-mc-famille .rig-mc-objet { margin-top: ${u(-.5)}; transform-origin: 50% 88%; }
.rig-mc-famille > span { max-width: ${u(6.6)}; }
.rig-mc-famille em { position: absolute; left: calc(50% + ${u(.75)}); top: ${u(-.4)}; padding: 0 ${u(.45)}; border-radius: 999px; font: 680 ${t(.8)}/${u(1.35)} "Segoe UI", system-ui, sans-serif; font-variant-numeric: tabular-nums;
  color: var(--rig-surface); background: var(--rig-texte); box-shadow: 0 0 0 ${u(.1)} var(--na-metal-3); transition: transform .32s cubic-bezier(.3, 1.9, .5, 1); }
.rig-mc-famille:has(+ .rig-mc-famille--visee) .rig-mc-objet, .rig-mc-famille--visee + .rig-mc-famille .rig-mc-objet { transform: translateY(${u(-.15)}) scale(1.13); }
.rig-mc-famille.rig-mc-famille--visee .rig-mc-objet { transform: translateY(${u(-.4)}) scale(1.4); }
.rig-mc-famille--visee em { transform: translate(${u(.7)}, ${u(-1.1)}); }
.rig-mc-famille[aria-current="true"] > span { font-weight: 700; color: var(--rig-accent); }
.rig-mc-famille:disabled { opacity: .4; cursor: default; }
.rig-mc-page :is(button, input):focus-visible { outline: 2px solid var(--rig-focus); outline-offset: 1px; }
.rig-mc-recherche input:focus-visible { outline: 0; }

/* L'arrivée : la barre, puis les cartes, puis la lettre. */
.rig-mc-page > :not(.rig-mc-recherche) { animation: rig-mc-arriver .42s cubic-bezier(.2, .9, .25, 1) backwards; }
.rig-mc-page > .rig-mc-colonne { animation-delay: .06s; }
.rig-mc-page > .rig-mc-lettre { animation: none; }
@media (prefers-reduced-motion: reduce) { .rig-mc *, .rig-mc *::after { animation-duration: .01s !important; transition-duration: .01s !important; } }

/* ---------- la liste des champs, au curseur ---------- */
.rig-mc-menu { position: absolute; z-index: 8; width: 330px; max-height: 320px; overflow: auto; padding: 4px; border-radius: 12px; font-size: 14px;
  background: var(--rig-surface); box-shadow: 0 0 0 1px var(--rig-bord), 0 10px 24px -10px var(--rig-texte); }
.rig-mc-menu__filtre, .rig-mc-menu__groupe { padding: 4px 10px; font-size: var(--rig-fs-dense); color: var(--rig-texte-2); }
.rig-mc-menu__groupe { font-weight: 600; }
.rig-mc-menu button { display: flex; justify-content: space-between; gap: 12px; width: 100%; padding: 5px 10px; border: 0;
  border-radius: 8px; background: transparent; color: var(--rig-texte); font: inherit; text-align: left; cursor: pointer; }
.rig-mc-menu button[aria-selected="true"] { background: color-mix(in srgb, var(--rig-accent) 20%, transparent); }
.rig-mc-page .rig-mc-menu small { flex: 0 1 auto; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: var(--rig-lettre-petite); color: var(--rig-texte-3); }
.rig-mc-menu span { flex: none; max-width: 220px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.rig-mc-menu img { max-height: 28px; max-width: 120px; background: #fff; }

/* Une fenêtre étroite : la lettre d'abord, les cartes dessous, la barre du bas toujours à sa place. */
@media (max-width: 860px) {
  .rig-mc-page { grid-template: ${u(3)} auto calc(var(--mc-haut) * .62) auto ${u(6.3)} / repeat(2, minmax(0, 1fr)); overflow: hidden auto; }
  .rig-mc-outils, .rig-mc-lettre { grid-column: 1 / -1; }
  .rig-mc-lettre { grid-row: 3; margin: 0; }
  .rig-mc-lettre > .rig-mc-defile { mask: none; }
  .rig-mc-scene { padding-bottom: ${u(1)}; }
  .rig-mc-dit, .rig-mc-dialogues { bottom: ${u(.8)}; }
  .rig-mc-lettre:has(> .rig-mc-dit) > .rig-mc-dialogues { bottom: ${u(4.8)}; }
  .rig-mc-colonne { grid-area: 4 / 1; height: ${u(34)}; }
  .rig-mc-colonne--droite { grid-column: 2; }
  .rig-mc-barre { position: sticky; bottom: 0; grid-row: 5; margin: 0; }
  .rig-mc-outils { flex-wrap: wrap; }
}

/* ---------- hors de la vue, et l'impression ---------- */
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

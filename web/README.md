# web/ — les écrans React de RigV3Desktop

Migration Blazor → React, commencée le 18/11/2026 (plan `plan-4021ed92`, fil chef
`conv-1985`). Le métier reste en C# (`Metier/`, non modifié). Ce dossier contient
les écrans réécrits en React 19 + TypeScript strict, construits par Vite dans
`wwwroot/app/rig-iles.js` (ignoré par git, reconstruit à chaque `dotnet build`).

Ce fichier est le **mode d'emploi d'un portage d'écran** : les lots 2 à 6 le suivent.
**Blazor est retiré depuis le 19/11/2026** (plan `plan-2a906eb0`, lot 3) : les
sections plus bas qui parlent de coquilles `.razor` et d'`IleReact` racontent
l'historique du portage ; l'état actuel est ci-dessous et dans « Ajouts du plan
« finir le passage à React », lot 3 ».

## Habit des écrans : références

Décision de Raphaël Vilain (19/12/2026, conv-2845 et conv-2846) : **toute vue neuve ou refaite** suit le design du
**nouvel accueil** (`src/accueil/nouveau/`, section « Le nouvel accueil » plus bas) et de **Commandes web**
(`src/ecrans/EcranCommandesWeb.tsx`, `src/ecrans/commandesWeb/`). Ce sont les deux références ; le dossier ouvert
(`src/plan/Visionneuse.tsx`) les suit depuis le plan `plan-206476cf` et sert d'exemple d'écran porté. Un écran plus
ancien n'est pas une référence de style, même s'il marche. Ce qu'un écran fait pour s'y mettre :

1. **Une seule peinture derrière les zones.** `Procedure` garde son cadre fixe et son fond opaque sous la peinture
   pour masquer l’accueil même quand `--rig-peinture` vaut `none`. Dans `rig-accueil.css`, les mêmes règles posent la
   peinture et le reflet sur ce cadre ou sur la racine qui les portait déjà (`.rig-tcw`, `.rig-eg`, `.rig-vged`).
   Laisser la grille `.rig-proc__corps` et les espaces entre zones transparents, sans filtre. Le cadre conserve
   `--rig-bandeau-h` et la puce de retour au dossier, même en fenêtre séparée.
2. **Chaque zone est un panneau : la classe `rig-panneau`.** La page pose le réglage Panneaux sur `<html>`, en
   `data-rig-panneaux="theme|clair|sombre|verre"` à côté de `data-rig-theme` (`src/composants/ThemeRig.tsx`).
   `wwwroot/rig-panneaux.css`, chargée la DERNIÈRE, peint la portée `.rig-panneau` : fond `--rig-panneau-fond` (la
   surface à `--rig-panneau-part` : foncée à la teinte du thème selon le thème, blanche en Clair, noire en Sombre, toutes trois
   pleines ; celle du thème à 50 % en Verre), flou `--rig-panneau-flou`, filet et ombre `--rig-panneau-ombre`. Sauf en Verre, elle re-déclare DANS le panneau
   `--rig-surface`, `--rig-fond(-2)`, `--rig-champ`, `--rig-texte(-2,-3)`, `--rig-bord(-faible)`, `--rig-accent`,
   `--rig-alerte`, `--rig-erreur`, les paliers et les verbes : tout ce que l'écran écrit avec ces jetons suit sans règle
   de plus. Les éléments autonomes `BarreListe` et `ProvenanceEcran` prennent `classe="rig-panneau"`. À l'intérieur
   d’une zone, omettre cette propriété, y compris pour la provenance déplacée au pied de la liste.

   **Avec liste**, suivre `src/ecrans/EcranDemandes.tsx`. Sous `.rig-proc__corps`, mettre directement
   `<aside className="rig-criteres rig-panneau">` et `<ListeModerne>` côte à côte. `Procedure` fournit
   `HabitDesListes` aux listes de premier niveau et `ListeModerne` l'arrête pour ses enfants. Un conteneur
   intermédiaire empêche le repérage et le repli des critères. Ouverts en colonnes, ils gardent les couleurs du
   panneau, mais la barre porte leur fond. Un formulaire latéral garde son propre panneau. Si la liste est déjà
   dans une zone habillée (tableau de Commandes web), elle n’ajoute aucun panneau. Dans le corps commun,
   placer `EnteteListe` en premier pour séparer la recherche des résultats. `ListeModerne` applique alors
   `rig-panneau--groupe` et le fond des résultats s’ancre sous la barre, même quand les filtres changent de hauteur.

   **Sans liste**, habiller les résultats avec `rig-resultats-proc rig-panneau` (entête `rig-resultats-proc__entete`,
   titre `rig-kicker`, compteur `rig-resultats-proc__compte`). Pour une zone libre, employer `rig-zone rig-panneau`
   avec un `Intitule` et `rig-zone__actions`. Ajouter `rig-zone--defile` si la zone défile, en gardant les menus
   hors de la partie qui coupe le contenu. Pour une seule colonne, ajouter `rig-proc__corps--simple` au corps.
   Une attente ou un message autonome prend `rig-vide rig-panneau` ou `rig-message rig-panneau` et `role="alert"`
   en cas d’erreur. Les styles communs sont dans `rig-listes.css`.
3. **Les règles de l'écran ne peignent pas ses panneaux.** Un sélecteur plus précis qu'une classe seule qui pose
   `background`, `box-shadow` ou `backdrop-filter` passe devant la portée : le panneau ne suit plus le réglage
   (`Visionneuse.test.tsx` le refuse pour le dossier). Une ombre propre se compose AVEC la portée, en COMMENÇANT par
   elle : c'est l'ombre à halo des références, une seule règle pour Commandes web et le dossier,
   `.rig-tcw .rig-panneau, .rig-vged .rig-panneau { box-shadow: var(--rig-panneau-ombre), 0 0 26px -6px var(--rig-panneau-halo); }`,
   le halo (`--rig-panneau-halo`, l'accent pâli) déclaré sur ces mêmes panneaux. Le corps commun des procédures
   en bénéficie déjà. Une teinte d'écran
   qui lit `--rig-texte` ou `--rig-surface` se déclare sur `.ecran, .ecran .rig-panneau` pour être recalculée dans le
   panneau. Les jetons des panneaux pleins ne s'écrivent jamais à la main : `npm run charte` (`charte.ts`,
   `charte.test.ts` mesure chaque texte à 4,5:1).
4. **Les formes des références**, toutes dans les jetons du panneau : coins des panneaux 18 px
   (`--rig-vged-arrondi` au dossier) ; recherche, filtres, champs et gestes en **pilule** (`border-radius: 999px`) ;
   titre d'un panneau-liste dans l'accent, 600 en 14 px, son nombre dans une pilule du texte (`.rig-tcw__liste-titre`
   et `.rig-tcw__liste-nombre` ; au dossier, l'arbre, le Fil et l'Historique) ; surtitre en petites capitales mono
   dans l'accent pour une section (« COMMANDE », « DOSSIER RCS ») ; lignes douces (ni filet ni fond au repos, voile du
   texte au survol) ; geste premier cerclé d'accent (`inset 0 0 0 1.5px var(--rig-accent)`), geste second dans le texte.
5. **Les pièges d'un panneau flou.** `backdrop-filter` fait du panneau un contexte d'empilement : un menu qui doit
   passer sur le panneau voisin met un `z-index` sur SON panneau (entête du dossier : 5 ; éditions : 1). Il devient
   aussi le repère des `position: fixed` : une liste ouverte se place par `repereFixe` (`src/composants/placeListe.ts`).
   Une liste déroulée bornée par la fenêtre mesure sa place (`bornerListe`, `Visionneuse.tsx`) plutôt qu'un
   `calc(100vh - N px)` qui suppose sa hauteur d'arrivée.
6. **La preuve.** `src/test/feuille.ts` (`lireRegles`, `auRepos`, `jetonsDuPanneauCss`, `horsDuPanneau`) dit si
   chaque couleur appliquée est un jeton du panneau (modèle : `Suivi.test.tsx`, `Modales.test.tsx`). À l'écran :
   `.\verifier-copie.ps1 -Compte <agent de test> -Theme <code> -Panneaux <theme|clair|sombre|verre> -Capture x.png`,
   au moins porcelaine (clair) et abysses (sombre) × les quatre matières, capture posée à côté de Commandes web
   (`node <Autowin>\scripts\maquette-cote-a-cote.mjs --paire <commandes-web.png> <ecran.png>`).

## Les blocs teintés : l'allure « La coulée nette »

Un groupe de champs ou d'informations est un **bloc** à bandeau de couleur, deux petits par ligne. Tout est commun : ne rien recopier dans
la feuille d'un écran. Modèle : `src/ecrans/formes/FormeSaisie.tsx`. Une liste ou un tableau reste une liste : elle ne prend que les textes.

```tsx
const titres = ['Dossier RCS', 'Dirigeants']
const familles = famillesDe(titres)                                    // composants/blocs.ts : la teinte, lue dans le titre
const larges = blocsLarges([{ champs: 3 }, { champs: 2, liste: true }]) // pleine ligne : 9 champs, une liste, ou pas de petit voisin
<Mosaique>{titres.map((t, i) => <Bloc key={t} titre={t} teinte={familles[i]!.teinte} large={larges[i]} compte="2 / 3">…</Bloc>)}</Mosaique>
```

- **Composants** (`src/composants/Mosaique.tsx`) : `Mosaique` (la grille), `Bloc` (`titre`, `teinte` ; au choix `compte`, `large`, `sujet`,
  `rang`, `faite`, `actif`, `enErreur`, `entrer`, `classe`). Avec une liste de sections à gauche : `Parcours`, `SectionsAGauche`,
  `CadreDefilant`, conduits par `useMosaique({ nombre, courante, choisir })` (`src/composants/useMosaique.ts`) : `mener` (clic à gauche),
  `entrer` (sur chaque `Bloc`, avec son `rang`), `zone` et `vise` (donner le tout à `CadreDefilant`). `Parcours` remplit un parent en
  colonne flexible **qui a une hauteur** ; sans elle, rien ne défile et le titre du bloc choisi ne se colle pas. Section d'écran généré :
  `tailleDeSection(s)`.
- **Écran fait main sans liste de sections** : `<MosaiqueDe groupes={[{ titre, champs, contenu }]} />` (`src/ecrans/guichet/MosaiqueDe.tsx`) pose
  la teinte et la largeur de chaque groupe ; un groupe `false` ne se montre pas.
- **Classes** (`wwwroot/rig-blocs.css`) : `.rig-mosaique` ; `.rig-bloc`, `--large`, `--actif`, `--erreur`, `__tete`, `__titre`,
  `__pastille`, `__compte`, `__corps`, `__aide`, `__consigne`, `__suite` ; `.rig-bloc__champs` sur la grille de champs d'un écran fait main ;
  `.rig-parcours`, `__gauche`, `__droite`, `__defile`, `__avancement`, `__famille`, `__dit` ; `.rig-gestes-hauts` sur une rangée de
  `.rig-lm-outil` hors d'un parcours. Teintes : `.rig-lm-t-bleu|vert|violet|orange|cyan|ardoise|rouge|gris`.
- **Textes** (jetons de `rig-charte.css`, 14 à 17 px selon la place) : `--rig-lettre` (corps), `--rig-lettre-libelle`,
  `--rig-lettre-petite` (jamais sous 13 px ; 12, puis 11 à 50 %, si l'agent a baissé la taille des textes, `rig-tailles.css` ; au-delà de 120 %, la page entière s'agrandit, `PageWeb.Agrandissement`), `--rig-lettre-bloc`, `--rig-lettre-ecran`. Ils servent partout, sans conteneur : ils suivent
  le plus proche s'il y en a un, sinon la fenêtre. Ne pas en poser un exprès autour d'un écran.
- **Preuves** : `petitsTextesDe('wwwroot/<feuille>.css', ['.rig-mon-ecran'])` (`src/test/textes.ts` ; `petitsTextes(css)` pour un texte)
  rend les textes sous 13 px, à comparer à `[]`. `.\tests.ps1 CharteCheck` mesure chaque `color` de `rig-blocs.css`.
- **Garde-fous de toutes les vues** (`src/test/allure.test.ts`) : aucun texte sous 13 px dans aucune feuille (`PETITS_PERMIS`), aucun champ à
  remplir hors d'un bloc, d'un tableau ou du volet de critères (`HORS_BLOC_PERMIS`, lu par `src/test/champs-en-bloc.ts` à travers les fonctions
  et les composants). Un refus se corrige dans l'écran ; une exception s'y écrit avec sa raison (papier, pastille, icône, agencement gardé), et
  celle qui ne sert plus rougit aussi.

## Une saisie commencée ne se perd pas

Demande du 22/12/2026 (conv-3074) : un agent qui commence à remplir un écran, le quitte, ferme le programme ou change de serveur
RDS retrouve l'écran **rempli**, avec la date de sa saisie et « Repartir à vide ». Le mécanisme est commun (`src/brouillons.tsx`,
`src/saisies.ts`, `src/plan/ecransGardes.ts`, `Pont/SaisiesServeur.cs`) ; un écran range ce que l'agent remplit par `useBrouillon`.

- **Un écran neuf est gardé ou déclaré.** `src/saisiesGardees.test.ts` rougit sur un écran de l'aiguillage qui n'est ni converti
  (ci-dessous) ni déclaré sans saisie avec sa raison, et sur un champ que `useBrouillon` ne garde pas, dans les écrans, les
  composants, le plan de travail et l'accueil. Il remonte de la valeur montrée à ce qui la porte (`src/test/champs-saisis.ts`) :
  un critère se déclare comme tel, une valeur qui part au C# par un geste avec l'endroit qui la garde. La page ne
  regarde plus les champs d'elle-même : ce qui n'est pas rangé se perd. Un écran générique n'a rien à faire, sa forme garde.
- **Quitter l'écran** (onglet fermé, ouvert pour une autre affaire) : il reste monté, caché, et revient tel quel. Sans saisie, il
  est reconstruit et relit la base.
- **Fermer, planter, changer de serveur** : la saisie vit dans la base du greffe (`soc.SaisieEnCours`), une ligne par agent, écran
  et contexte ; rien sur le disque du poste. La page la dépose à chaque changement, `Pont/SaisiesServeur.cs` fait foi entre les
  fenêtres et l'envoie une seconde plus tard, tout de suite si elle est finie, et à la fermeture. Un plantage perd donc une seconde
  de frappe au plus. Serveur coupé : l'agent continue, tout part à son retour. Sans serveur, l'application marche comme avant.
- **Ce qui la finit** : une écriture qui rend un `ResultatGeste` « fait » (vue passer par `suivreAppels`, `src/pont.ts`), des
  champs vidés, « Repartir à vide » ; sinon le ménage, 30 jours sans changement. Une écriture qui rend autre chose appelle
  `useFinDeSaisie()` ; un écran à session dit lequel de ses gestes a enregistré (`finit`, `PontDeSession`).
- **Une fiche parmi d'autres dans le même écran** : sa saisie se range **par objet** (`useBrouillon('client ' + id, {})`). Si
  l'objet disparaît par un geste de l'écran (supprimé par lot), `useOublierBrouillon()` efface la sienne.
- **Les fenêtres** : un onglet sorti a sa propre page, la saisie l'y suit. Seule reste un fichier joint : l'onglet ne sort pas, la
  page dit pourquoi, et la fenêtre qui en porte un se cache au lieu de se fermer.
- **Une affaire et ce qui se pose dessus** : le Fil et « Signaler un défaut » ont leur saisie, même sans onglet, et « Compléter le
  signalement » une par numéro de suivi (`src/plan/saisiesAnnexes.ts`) ; Jarvitel, par `src/saisieAPart.ts`. La fiche d'informations,
  « Écrire un courrier », « Envoyer par mail », une tâche et les changements du panneau « Éditions » pas encore envoyés
  (`Pont/PlanTravailEditions.cs`) vivent en C# (`Pont/SaisieTenue.cs`). Fermer une de ces fenêtres garde sa saisie ; rien ne
  s'envoie seul.

### Convertir un écran fait main

Deux crochets de `src/brouillons.tsx` prennent la place de `useState` :

- `useBrouillon(cle, depart)` : ce que l'agent **remplit**. C'est lui qui commence la saisie ;
- `useRepere(cle, depart)` : **où il en était** (fiche ouverte, étape, onglet, critères). Gardé avec la saisie, il ne la
  commence pas.

```tsx
export function EcranArrivee() {
  const [ouverte, setOuverte] = useRepere<number | null>('arrivée ouverte', null)        // un identifiant, pas la fiche
  const [saisie, setSaisie] = useBrouillon<Partial<Arrivee>>(`arrivée ${ouverte ?? 'neuve'}`, {})   // les champs changés
  const [lue, setLue] = useState<Arrivee | null>(null)                                   // relue en base, jamais gardée
  const valeur = { ...lue, ...saisie }
  return <div className="rig-proc__corps" data-saisie-tenue="">…</div>                   // sur la RACINE de l'écran
}
```

- **`data-saisie-tenue` sur la racine**, une fois TOUS les champs passés par `useBrouillon` : c'est ce que le contrôle cherche.
- **Départ vide** (`{}`, `''`, `[]`, `null`) : une valeur vide n'est pas une saisie. Un champ prérempli (date du jour, client) se
  calcule à l'affichage (`saisie.date ?? aujourdHui`) ; un effet qui le poserait à la réponse du serveur écraserait ce qui revient.
- **Que des identifiants et des champs changés** : ni la fiche lue, ni un compte rendu. Un champ remis à sa valeur lue se retire
  du brouillon.
- **Le même champ corrigé par un collègue entre-temps** : l'agent le voit sur le champ et choisit ; rien ne part avant. Une fiche relue
  passe par `useFicheModifiee(cle, lue)` (`src/ecrans/ficheModifiee.ts`) à la place de `useBrouillon` : elle garde, avec chaque
  champ changé, la valeur que l'agent avait sous les yeux (la seule donnée lue qui se garde). L'écran montre `AvisCroises` en tête,
  passe `enErreurs(choix)` à ses `ChampTenu` (`src/ecrans/formes/entreTemps.tsx`), et son envoi commence par
  `if (rouges.retenir(choix, setAnnonce)) return` (`useErreurs`). Modèle : `EcranActeurs.tsx`.
- **Valeurs** : JSON, plus `Set`, `Map`, `Date`. Le reste (fichier, élément de page) est écarté, et l'écran le dit à la reprise.
  Un fichier en texte (base64) ou un mot de passe se déclare : `{ jamaisGarde: (v) => ({ ...v, secret: '' }) }` (les formes :
  `sansFichiers`), et `ecarte` donne la phrase dite à la reprise quand ce n'est pas une pièce jointe.
- **La forme d'une valeur change ?** Une valeur gardée d'un autre genre que `depart` est écartée, et un écran qui casse dessus
  s'ouvre à vide en le disant. Quand `depart` vaut `null`, ou pour un contrôle plus fin : `{ lisible: (v) => … }`.
- **Clé stable** d'un démarrage à l'autre : un identifiant de la base, jamais un rang ni un numéro de session.
- Une écriture qui ne rend pas de `ResultatGeste` appelle `useFinDeSaisie()`, et l'écran vide ses brouillons (`setSaisie({})`).

Le test type : `src/test/programme-rouvert.tsx` (l'écran seul, fermé puis rouvert) ; l'application entière :
`src/composants/SaisieGardee.test.tsx` (« Le programme rouvert »). Dans la vraie application : `.\verifier-copie.ps1 -Rouvrir`.

## Comment ça tient ensemble

```
MainWindow / FenetreVue / FenetreDocument (WPF, controle WebView2 direct)
                     │  Pont/PageWeb.cs : https://rigv3.example/ = wwwroot/
                     │  (sous dev.ps1 : la page vient du serveur Vite)
                     ▼
               wwwroot/index.html ──> app/rig-iles.js   (web/src/main.ts)
                     │  demarrer(#app) : appeler('Racine.Ouvrir')   (web/src/racine.tsx)
                     ▼
               Pont/Racines.cs  RacinePlanTravail / RacineDocumentDetache
                     │  { composant, proprietes, rappels, bords }
                     ▼
               web/src/composants/Application.tsx (ou DocumentDetacheVue.tsx)
                     │  -> src/plan/Aiguillage.tsx -> web/src/ecrans/EcranX.tsx
                     │  appeler<T>('EcranX.Methode', …)       (web/src/pont.ts)
                     ▼
               Pont/Repartiteur.cs ──> Pont/EcranX.cs [JSInvokable("EcranX.Methode")] ──> Metier/
```

- **Racine** : chaque fenêtre WPF a sa racine C# (`Pont/Racines.cs`) ; la page la
  demande au chargement (`Racine.Ouvrir`) et monte le composant nommé dans un
  `div[data-ile]` en `display:contents` (aucune boîte). Le C# renvoie la racine de
  lui-même quand elle change (évènement `racine`) : React re-rend sans perdre son état.
- **Pont** : `web/src/pont.ts` est le **seul** fichier de `web/src` qui parle
  au C# (`src/regles.test.ts` le vérifie). Il reste générique : aucun nom d'écran.
- **Registre** : `iles.ts` rend montable tout `src/ecrans/<Nom>.tsx` et
  `src/composants/<Nom>.tsx` qui exporte `export function <Nom>`. Aucune
  liste à tenir : deux lots en parallèle ne se marchent pas dessus.

## Porter un écran, pas à pas

1. **Capture AVANT.** Compile l'appli dans ta copie de travail
   (`dotnet build RigV3Desktop.csproj`, jamais dans `D:\RigV3Desktop` — voir
   `CLAUDE.md`), lance cet exe sur ton bureau caché, ouvre l'écran, capture.
   Capture aussi chaque état visible (bascule allumée, onglet choisi…).
2. **Le `.tsx`** : `web/src/ecrans/EcranX.tsx`, `export function EcranX(props)`.
   Recopie le balisage **à l'identique** : mêmes balises, mêmes classes
   (`class` → `className`), même ordre. Garde en tête le commentaire qui cite
   la procédure RIG v2 (`PROC_XXX`) : `SaisieCheck` l'exige.
   **« À saisir / À lire »** : un champ que l'agent remplit va dans `<ZoneSaisir>`, une valeur qu'il ne
   change pas dans `<ZoneLire>` avec `<TuileLue>` (`src/ecrans/formes/commun.tsx`), jamais dans un champ
   bloqué (`readOnly` sans condition) : `src/regles.test.ts` le refuse. Les critères d'une recherche
   n'en sont pas. Modèle : `EcranFicheClient.tsx`.
3. **Le pont** : `Pont/EcranX.cs`, `public static class EcranX` dans
   `namespace RigV3Desktop.Pont`, méthodes `[JSInvokable("EcranX.Methode")]`
   statiques qui **délèguent** à `Metier/` sans le modifier. Un fichier par
   écran : ne touche jamais au pont d'un autre lot.
4. **La coquille** : le `.razor` ne garde que son commentaire d'origine (+ une
   ligne « porté en React ») et
   `<IleReact Composant="EcranX" Proprietes="…" Rappels="…" />`. Exemple
   complet avec rappel : `Components/Ecrans/EcranVerrous.razor`.
5. **Les tests** : `web/src/ecrans/EcranX.test.tsx` (vitest), avec le faux
   pont de `src/test/faux-pont.ts` (ex-`faux-dotnet.ts`). Un banc C# de `tests/` qui relisait
   le `.razor` tient la **même règle** sur le `.tsx` ou l'exécute par le pont
   (exemple : `tests/AlertesCheck`, section « 2 ter »). Jamais supprimé, jamais
   desserré : autant de vérifications ou plus.
6. **Capture APRÈS et comparaison**, même état, même taille de fenêtre :

   ```
   cd web
   npm run comparer -- avant.png apres.png --haut 80
   ```

   `--haut 80` ignore la barre d'onglets du haut (elle varie d'un lancement à
   l'autre). Le résultat attendu est **0 pixel différent** ; sinon ouvre
   l'image `apres-diff.png`, les pixels qui diffèrent y sont en rouge.
7. **Preuves de fin** : `.\compiler.ps1` = 0 et `.\tests.ps1` = 0.

## Ce qui passe par le pont, et ce qui reste dans le `.tsx`

| L'écran Blazor… | Côté React |
|---|---|
| lisait `Metier/` (`JeuDemo`, `AlertesGreffe`…) | une méthode de `Pont/EcranX.cs` |
| calculait sur `Metier/` dans son `@code` (filtre, tri, regroupement) | **dans le pont**, à l'identique : même résultat, même ordre (le tri de chaînes .NET n'est pas celui de JS) |
| déclarait ses propres listes de démo dans `@code` | constantes du `.tsx` |
| tenait un état d'écran (saisie, bascule, onglet) | `useState` |
| recevait un `[Parameter]` valeur | `Proprietes` de l'île |
| levait un `EventCallback` | `Rappels` de l'île → fonction en props |

## Pièges déjà rencontrés (lot 1)

- **Les blancs entre éléments en ligne.** Razor garde l'espace entre
  `</button>` et `<span>` écrits sur deux lignes ; JSX le supprime. Dans un
  bloc qui n'est pas en colonne souple (flex), ça décale ce qui suit de la
  largeur d'une espace. Écris `{' '}` là où l'original avait ce blanc
  (Factures : la pastille « Solde client », vue à la comparaison des captures).
- **Les nombres.** `ToString("N2")` sous fr-FR → `nombre(x, 2)` de
  `src/format.ts` (virgule décimale, milliers séparés par U+202F comme .NET).
  Les montants se calculent en **centimes entiers** (`centimes`, `euros`) :
  le C# calculait en `decimal`, exact.
- **`@bind` d'un nombre** : une saisie illisible ne remet pas la valeur à
  zéro. Garde le texte saisi ET la dernière valeur lisible (Factures,
  « Montant encaissé »).
- **Réponse du pont** : elle arrive après le premier rendu. Tant qu'elle n'est
  pas là, n'affiche pas « aucun résultat » (ce serait faux) ; et ignore une
  réponse périmée (voir le `useEffect` d'`EcranVerrous.tsx`).
- **NODE_ENV du poste.** La construction fixe elle-même le mode production
  (`vite.config.ts`). Ne la fais pas dépendre de l'environnement : avec
  `NODE_ENV=development` en variable globale, l'écran restait vide
  (`o.jsxDEV is not a function`).
- **Rechargement de la vue** (F5, reprise à chaud) : la page JS disparaît
  avant que Blazor détruise les composants. `IleReact` ignore alors la
  `JSException` du nettoyage, comme `Home.razor` ; sans ça l'appli se fermait.
- **Voir la console JS** sur le bureau caché : F12 dans la fenêtre RIG
  (outils de développement activés en Debug).

## Ajouts du lot 2 (Réquisitions, Commandes web) : l'écran à session

- **Quand** : l'état de l'écran est fait d'objets de `Metier/` que `Metier/`
  modifie lui-même (`TraitementCommandes.Appliquer`, `CommandeRequi.TravailFrais`…)
  et presque chaque valeur affichée sort d'une de ses règles. Recopier cet état
  dans React recopierait les règles. Le `@code` est alors **déplacé tel quel**
  dans `Session<Nom>` de `Pont/Ecran<Nom>.cs` (mêmes membres, mêmes noms) ; le
  `.tsx` ne tient que la vue rendue et remonte chaque geste (`src/session.tsx` :
  `useSession`, `Saisie`).
- **Contrat** : `Ecran<Nom>.Ouvrir()` → vue ; `Ecran<Nom>.Agir(session, geste,
  valeur)` → vue après le geste ; `Ecran<Nom>.Fermer(session)`. Un geste inconnu
  lève une exception (jamais ignoré). Sessions rangées par `Pont/SessionsEcran.cs`.
- **Bancs** : un banc qui relisait le `.razor` relit les règles dans le pont et
  le balisage dans le `.tsx`, puis **joue les gestes** en appelant
  `Ecran<Nom>.Agir` comme React (`tests/RequiCheck` section 9,
  `tests/CommandesWebCheck` section 5 : chaque vue comparée à ce que `Metier/`
  calcule sur un jeu témoin). Le `.csproj` du banc passe alors en
  `net10.0-windows` + `UseWPF` + `ProjectReference` vers `RigV3Desktop.csproj`,
  et le code ajoute `using System.IO;` (les usings implicites de WPF l'omettent).
  `tests/TriCheck` trouve seul la classe `Session<Nom>` d'un écran à session.
- **Blancs autour d'un `@foreach`** (précision à la note du lot 5 ci-dessous) :
  Razor ne retire que les blancs **seuls**. Un texte qui *finit* par un blanc
  juste avant le `@foreach` (« — avec ») ou qui *commence* par un blanc juste
  après (« · 2 à traiter ») le garde : écris `{' '}` des deux côtés du `.map`
  (Commandes web, ligne « Enveloppe », vu à la comparaison des captures :
  998 pixels décalés, puis 0 après correction).
- **Pièges** : une regex de banc qui contenait un vrai saut de ligne doit
  écrire `\r?\n` (un `.cs` neuf peut être en LF, l'ancien `.razor` était en
  CRLF) ; un contrôle « le `.tsx` ne recopie aucune règle » se fait sur son code
  **sans les commentaires** (l'en-tête cite le fichier de règles). Avant d'exiger
  qu'un geste « change l'ordre », vérifie que le jeu d'exemple le permet : sur
  l'onglet « À traiter », les rapprochements directs sont déjà en tête.
- **Copie « avant » exportée** (`git archive <commit>` dans `%TEMP%`) : ne relie
  **jamais** son `web/node_modules` à celui de ta copie par une jonction. Sa
  première compilation lance `npm ci` (cible `InstallerWeb`), qui vide
  `node_modules` à travers le lien, donc le tien aussi (vu au lot 2, réparé par
  le `npm ci` suivant). Laisse la compilation l'installer.
- **État de l'appli lancée pour une capture** : pose `RIGV3_ETAT=<fichier jetable>`
  avant `hdesk-lancer.ps1` (le lanceur transmet son environnement), sinon l'appli
  écrit dans `%APPDATA%\RigV3\accueil.json`, les réglages de l'utilisateur.
  Partir du même fichier pour « avant » et « après » rend aussi les captures comparables.

## Ajouts du lot 5 (écrans juridiction et éditions)

- **`src/criteres.ts`** : les gestes des écrans de recherche, à reprendre
  plutôt qu'à réécrire — `dateCourte` (`ToString("dd/MM/yyyy")` d'une date
  tenue en `aaaa-mm-jj`), `contientSansCasse` (`Contains(…, OrdinalIgnoreCase)`),
  `estBlanc` (`IsNullOrWhiteSpace`), `distinctsTries` (`Distinct().Order()`,
  ordre fr-FR) et `entierLisible` (le `@bind` d'un `int`).
- **Les boutons de `.rig-criteres__actions`** : ce bloc n'est PAS en colonne
  souple ; les boutons y sont en ligne et Razor gardait un blanc entre eux.
  Mets `{' '}` entre deux boutons écrits sur deux lignes dans le `.razor`
  (sinon ils se collent). Pas de blanc à recopier autour d'un `@foreach` /
  `@if` : Razor les supprimait déjà.
- **`iles.test.tsx`** lit la liste des écrans montables sur le disque : un
  écran ajouté n'y demande aucune ligne.
- **Captures du bureau entier** (`hdesk-observe.ps1`, 1920×1080) : la fenêtre
  commence à y = 66, sa barre d'onglets finit vers y = 137 — compare avec
  `--haut 140`, pas 80. L'appli met quelques secondes à accepter un geste
  après son lancement : capture d'abord l'accueil, sinon la première capture
  montre l'accueil au lieu de l'écran voulu.

## Ajouts du lot 3 (recherche d'affaires, dossiers, courrier) : les morceaux de texte

- **Un morceau par `@expression`.** Razor crée un nœud de texte pour chaque
  `@expression` et un pour chaque texte écrit entre elles :
  `@n dossier(s)` donne « 3 » puis « dossier(s) ». Chromium mesure chaque nœud
  à part et arrondit sa largeur : une seule chaîne assemblée (`` {`${n} dossier(s)`} ``,
  ou une concaténation) se dessine décalée d'une fraction de pixel, et tout ce
  qui suit glisse avec. Vu au lot 3 : « 0 / 4 » de Tâches en lot élargissait une
  colonne du tableau (134 pixels différents), « 10 affiche(s) · 4 sans image »
  d'Actes (25 px), « role 2026F00087 » de la recherche (20 px) ; tous à 0 après
  correction. **Règle : chaque `@x` du `.razor` = un `{x}` du `.tsx`**, le texte
  entre deux en morceau séparé : `{n}{' affiche(s) · '}{m}{' sans image'}`
  (`{n} dossier(s)` écrit sur une ligne convient aussi). Jamais de gabarit
  `` `${…}` `` pour un texte affiché. Seul le découpage compte : un blanc qui se
  replie (`"\n      "` contre `" "`) se dessine pareil.
- **Le blanc garde sa place.** « pour le SIREN » : Razor retirait le blanc entre
  le bouton et le `@if`, mais gardait celui du DÉBUT du `span`
  (`<span>\n  pour le SIREN @x`). Ce blanc se dessine dans la police du `span`
  (6,7 px en chasse fixe), pas dans celle du parent (3,3 px) : écris
  `<span>{' pour le SIREN '}{x}</span>`, pas `{' '}` avant le `span` (bouton
  décalé de 2 px sinon). De même « N dossier(s) » suivi d'un `@if` : le blanc
  reste à la fin du morceau (`{' dossier(s) '}`), la puce suivante n'en a pas.
- **Le test** : `morceaux(el)` (`src/test/morceaux.ts`) rend les nœuds enfants
  d'un élément ; les tests d'écran du lot 3 vérifient le découpage exact
  (`expect(morceaux(compte)).toEqual(['2', ' affichee(s) sur ', '12'])`), rouge
  sur une chaîne assemblée.
- **Trouver le morceau qui diffère** quand une capture n'est pas à 0 : relève,
  avant et après, chaque nœud de texte rendu avec ses boîtes
  (`Range.getClientRects()`, au 1/100 px) et compare les deux listes ; le premier
  écart nomme le morceau fautif. Le port `--remote-debugging-port` passé par
  `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS` n'est pas ouvert par ce WebView2
  (157, constaté le 19/11) : un script ajouté à l'`index.html` d'une copie
  jetable, qui envoie l'arbre à un petit serveur local, fait l'affaire — à
  retirer avant tout commit.

## Ajouts du lot 6 (composants de l'accueil : arbre, fiche, Kbis, icônes, fenêtre détachée)

- **Composants, pas écrans** : `src/composants/<Nom>.tsx`, montés par leur
  coquille `Components/<Nom>.razor` (mêmes `[Parameter]`). Home.razor et
  `FenetreDocument` (racine `DocumentDetacheVue`) n'ont pas changé.
- **Paramètres vivants** (HashSet des nœuds ouverts, `AccueilEtat`, la fonction
  `Lire` du Kbis, l'emplacement de `DocumentPartage`) : ils ne traversent pas.
  La coquille appelle elle-même `Pont/<Nom>.Vue(...)` (C# simple, sans
  `[JSInvokable]`) et passe la vue calculée en `Proprietes` ; `IleReact` ne
  renvoie que si le JSON change. C'est le cas d'`ArbreGedNoeud`, `ApercuKbis`,
  `DocumentDetacheVue` (abonnée à `Emplacement.Change`).
- **Composant récursif** (`ArbreGedNoeud`) : UNE île à la racine, la récursion
  est dans le `.tsx`. Chaque ligne porte un identifiant d'IDENTITÉ
  (`ConditionalWeakTable`, car `NoeudGed` est un record à égalité de valeur) ;
  la coquille retrouve le nœud d'un geste par l'index rempli au dernier rendu,
  puis lève l'`EventCallback` d'origine (tuple `(NoeudGed, MouseEventArgs)` refait
  côté C#).
- **Session ouverte par la coquille** (`FicheInformationsDossier`, comme
  `EcranTachesLot`) : `Parametrer` rend vrai seulement si ce que la vue lit HORS
  session a changé (paramètres par identité + trace du dossier) — la coquille
  incrémente alors `version`. Sans ça, chaque rendu de l'accueil (minuteries
  comprises) ferait relire la vue. Les `EventCallback` levés par un geste
  (`ChampModifie`, `ToutAffiche`) reviennent dans `vue.rappels` ; React les
  remonte à la coquille, même si la vue de ce geste est dépassée.
- **`@onchange`** d'un champ : `Saisie` avec `quand="change"` (`src/session.tsx`).
- **Même `<input>` réutilisé par Razor** : en saisie guidée, le texte tapé
  restait affiché dans le champ suivant sans y être écrit (capture « avant » du
  19/11). Le `.tsx` recrée le champ par `key={cle}` : c'est le seul écart voulu
  avec la capture d'avant.
- **Icônes SVG** : les mêmes chaînes que la `MarkupString` du `.razor`, posées par
  `dangerouslySetInnerHTML` (constantes du fichier, jamais une saisie).
- **Table sans `<tbody>`** dans le `.razor` : le `.tsx` l'écrit (le navigateur
  crée de toute façon ce groupe de lignes ; React refuse `<tr>` sous `<table>`).
- **Parcours de captures** rejoué à l'identique avant/après : 24 états (fiche,
  menu, historique, verrou, saisie guidée, arbre replié/filtré, renommage,
  menu « ⋮ », fenêtre détachée et zoom). Deux passages : 20 états à 0 pixel à
  chaque fois ; le reste = l'écart voulu ci-dessus, 3 pixels de teinte ≤ 2/255 au
  bord de l'arbre, et selon le passage un curseur de saisie qui clignote ou
  l'anneau animé d'une tuile de l'accueil (teinte 1/255) — hors de ce lot.

## Ajouts du plan « finir le passage à React », lot 1 : l'accueil

- **La coupe avec le plan de travail (lot 2).** L'accueil = `header.rig-barre` et
  `div.rig-accueil` entiers (menu, entête, recherche, chiffres du jour, « Proue »,
  grille et corps des tuiles), rendus par trois îles : `ThemeRig` (pose
  `data-rig-theme` sur `<html>`, montée dans TOUTES les fenêtres, ne dessine rien),
  `BarreRig` et `Accueil` (`src/composants/`). Leurs morceaux sont dans
  `src/accueil/`. Le plan de travail (onglets, `rig-proc`, `rig-vged`, modales,
  Échap, pagination des étapes) et le ROUTAGE (`OuvrirCode`, `OuvrirAlerte`,
  `OuvrirParNumero`, `OuvrirDossier`, fonds d'affaires, `Groupes`, `Sujets`)
  restent dans `Home.razor` pour le lot 2.
- **Session tenue par Home, pas par React.** L'état de l'accueil est PARTAGÉ avec
  le plan de travail (`AccueilEtat`, login, thème) : `Home.razor` garde un champ
  `Accueil` (`Pont.SessionAccueil`, le `@code` déplacé tel quel) et s'en sert
  (`Etat => Accueil.Etat`, `Domaines => Accueil.Domaines`…). À chaque rendu, Home
  calcule la vue UNE fois (`Accueil.Vue(ContexteDeLAccueil())`) et la passe en
  `Proprietes` : les minuteurs (performance chaque seconde, actualités chaque
  minute) arrivent ainsi sans code de plus ; `IleReact` ne renvoie que si le JSON
  change. Le contexte porte ce que seul le plan de travail sait (accueil
  recouvert, écran ouvert, résultats de recherche calculés sur son fonds).
- **Un seul rappel, `geste`** : `{ nom, valeur }` → `SessionAccueil.Agir`, qui rend
  une `DemandeAccueil` pour ce qui sort de l'accueil (ouvrir un écran, une
  alerte, un numéro, un résultat de recherche par son RANG ; login ou thème
  changé ; déplacer, réduire, agrandir, fermer la fenêtre). Un geste inconnu lève
  une exception.
- **Catalogue du menu** : `Pont/MenuAccueil.cs` (même indentation, lue par
  `tests/MenuGestesCheck`) ; `Home.razor` le relit par
  `Moments = Pont.MenuAccueil.Moments` (aiguillages, `tests/MotifCheck`).
- **Glisser-déposer** (ex-`activerPose` de `rig-accueil.js`) : `src/accueil/pose.ts`
  (géométrie, mêmes bornes que `PoserTuile` / `DimensionnerTuile`) et
  `Grille.tsx`. Pendant le geste la tuile suit le pointeur par son `style` React
  (z-index 60, `rig-widget--saisi`, `rig-grille--pose`) ; au lâcher, la pose part
  au C# et la tuile GARDE la pose lâchée jusqu'à ce que la vue la porte (pas de
  retour en arrière d'un aller-retour). `rig-accueil.js` ne garde que la
  pagination, le clavier et la barre d'onglets.
- **Listes déroulantes à valeur C#** : `src/accueil/Liste.tsx`, le pendant de
  `Saisie` — un `<select value>` contrôlé reviendrait sur l'ancien thème entre
  le choix et la réponse.
- **Les blancs, lus dans le code que Razor génère.** Plutôt que de deviner ce que
  Razor garde : `dotnet msbuild -t:Compile -p:EmitCompilerGeneratedFiles=true`
  (créer d'abord les dossiers `obj/Debug/net10.0-windows/generated/…/Components/Pages`,
  sinon CS0016) écrit `Home_razor.g.cs`, où chaque `AddContent` est un nœud de
  texte et chaque `AddMarkupContent("\r\n   ")` un blanc. Exemple : le blanc entre
  `</b>` et `@(…)` est RETIRÉ, celui entre `</b>` et `<span>` sur une même ligne
  est GARDÉ.
- **Captures** : parcours rejoué sur l'exe d'avant et d'après (clair : accueil,
  réglages de la barre, panneau des tuiles, profil, chiffres 1 et 3 dépliés, menu
  réduit, disposition « Par métier », widget déployé ; sombre : 5 états). Tous à
  0 pixel, sauf trois écarts qui changent aussi entre deux captures du MÊME exe :
  l'anneau « Hors délai légal » (animation infinie `rig-anneau-pouls`), une bande
  de 5 px au bord du panneau de profil, et un survol en transition ; le widget
  déployé diffère de 1/255 de teinte au plus, dans l'ombre derrière lui.
  Un glisser se joue sur le bureau caché par `D:\AutoWinOS\scripts\hdesk-glisser.ps1`.

## Ajouts du plan « finir le passage à React », lot 2 : le plan de travail

- **Home.razor n'est plus qu'une coquille.** Il monte UNE île, `Application`
  (`src/composants/Application.tsx`), avec `Plan.Vue()` en `Proprietes` et deux
  rappels : `geste` (l'accueil, `SessionAccueil.Agir`, inchangé) et `plan`
  (`SessionPlanTravail.Jouer`). Les noms des gestes de l'accueil et du plan se
  recouvrent (`favori`, `fermer`…) : deux rappels, jamais un seul.
- **Le `@code` de Home.razor est dans `Pont/PlanTravail.cs`** (`SessionPlanTravail`,
  déplacé TEL QUEL : mêmes membres, mêmes noms ; seules les attaches à Blazor ont
  changé). `Pont/PlanTravailVue.cs` porte les records de la vue (un par bloc du
  balisage, mêmes noms que `src/plan/types.ts`), `Vue()` et `Agir(geste, valeur)` :
  chaque `@onclick`/`@oninput`/`@onpointer…` du `.razor` est un geste nommé qui
  appelle la MÊME méthode. Un geste inconnu lève une exception.
- **Le balisage** est dans `src/plan/` : `Onglets.tsx`, `Procedure.tsx`,
  `Aiguillage.tsx` (le `@switch` : le SEUL fichier qui aiguille par code,
  `tests/NomMetierCheck`), `Visionneuse.tsx`, `Tache.tsx`, `Etapes.tsx`,
  `Apercu.tsx`, `Modales.tsx`. Les 37 écrans de `src/ecrans/` y sont montés
  DIRECTEMENT, avec les paramètres de leur coquille (les coquilles `.razor` ne
  sont plus montées par personne : le lot 3 les retire avec Blazor).
- **Écrans à session ouverts par le C#** : la fiche d'informations (trois branches
  = trois sessions, comme les trois composants du `.razor`) et les tâches en lot
  reçoivent l'état VIVANT de l'accueil ; `SessionPlanTravail` les ouvre, les
  `Parametrer` à chaque `Vue()` (version +1 si la vue a pu changer) et les ferme
  quand ils quittent la page. L'arbre (`ArbreGedNoeud.Vue`, index des nœuds du
  dernier calcul) et le Kbis (`ApercuKbis.Vue(…, LireSaisie)`) sont calculés dans
  `Vue()`.
- **Une vue périmée n'est jamais montrée.** Chaque geste du plan part numéroté
  (`GestePlan.Numero`), la vue dit le dernier numéro joué (`VueApplication.Geste`) :
  `Application` garde la vue montrée tant que la réponse au DERNIER geste n'est
  pas là. Sans ça, deux frappes rapides dans un champ faisaient revenir le texte
  intermédiaire (même parti que `useSession`).
- **`rig-accueil.js` est retiré** : clavier → `src/plan/clavier.ts`, glisser
  d'onglet (capture du pointeur, retour visuel) → `src/plan/glisse.ts`, pagination
  des étapes → `src/plan/pagination.ts`. Ce qui se faisait APRÈS le rendu en
  Blazor (amener la frise sur l'étape d'une pièce) part dans la vue
  (`Defilement { numero, index, doux }`) : la page le joue UNE fois, après avoir
  rendu la zone ; le numéro joué est tenu par l'application (il survit à la
  fermeture des étapes). `Pagination` avance quand une affaire s'ouvre (le
  `PaginationSuivie = false` du `.razor`).
- **Changements venus d'ailleurs** (minuteurs de l'accueil, fenêtre WPF refermée,
  étoile allumée dans une autre fenêtre) : `SessionPlanTravail.Planifier`, que la
  coquille branche sur `InvokeAsync(…; StateHasChanged)`, et l'événement `Change`.
- **Saisie à deux évènements** : `Saisie` (`src/session.tsx`) accepte `finir` en
  plus de `changer` (le `@oninput` + `@onchange` de la saisie guidée).
- **Écart de comportement, voulu** : ouvrir une pièce quand les étapes
  APPARAISSENT amène la frise sur l'étape de la pièce (« Statuts signés » →
  Capital), comme le code le demande. L'exe Blazor y arrivait une fois sur deux :
  `suivrePagination` mesurait l'étape visible (0) pendant que le défilement
  attendait, et la frise restait sur l'étape 1.
- **Bancs** : chaque banc qui relisait Home.razor relit la même règle dans
  `Pont/PlanTravail*.cs` ou `src/plan/*.tsx` ; `tests/PlanTravailCheck` (neuf)
  JOUE le parcours par `SessionPlanTravail.Agir` (dossier, étapes, saisie refusée
  puis acceptée, validation, onglets, Échap, tâche, filtre, impression, mail,
  validation hiérarchique) et tient que Home.razor n'est qu'une coquille.
- **Parcours avant/après** (bureau caché, 30 états, `%TEMP%\lot2-outils\parcours.sh`) :
  tous à 0 pixel sauf l'anneau animé « Hors délai légal », 2 pixels de teinte
  ≤ 7/255 au bord de l'arbre (déjà vus au lot 6) et l'étape ci-dessus. La fenêtre
  d'un onglet arraché naît sous le curseur RÉEL : le parcours la pose à une place
  fixe avant la capture, et la ferme par `WM_CLOSE` (sa croix), un clic tombant
  sur la fenêtre principale passée devant.

## Ajouts du plan « finir le passage à React », lot 3 : Blazor retiré

- **Plus de Blazor.** Plus aucun `.razor` (`Main.razor`, `_Imports.razor`,
  `Components/` : les coquilles et `IleReact` sont supprimées) ; le projet est en
  `Microsoft.NET.Sdk` et le paquet `Microsoft.AspNetCore.Components.WebView.Wpf`
  (figé sur 9.0.120) est remplacé par `Microsoft.Web.WebView2` 1.0.3179.45, la
  version que ce paquet tirait déjà. Contrôle **classique** `WebView2`, pas
  `WebView2CompositionControl` (la cause de la page blanche du BlazorWebView 10).
- **Les fenêtres** (`MainWindow`, `FenetreVue`, `FenetreDocument`) portent un
  `<wv2:WebView2 x:Name="Vue" />` et appellent `Pont.PageWeb.Brancher(Vue, Racine)`
  au chargement : un environnement WebView2 partagé (même dossier de données que
  BlazorWebView, `%LOCALAPPDATA%\RigV3Desktop.WebView2`), thème sombre des listes
  déroulantes, `wwwroot` sous `https://rigv3.example/`, aucune autre origine
  chargée ni écoutée. Leur racine (`Racine`) est fermée avec elles.
- **Racines** (`Pont/Racines.cs`) : `RacinePlanTravail` (ex-`Main.razor` + `Home.razor` :
  session du plan de travail, rappels `geste` et `plan`, bandes de bord dans la
  fenêtre principale non agrandie) et `RacineDocumentDetache` (ex-`DocumentDetacheVue.razor`).
  Même cycle de vie : ouverte à la première demande de la page (un rechargement
  la retrouve telle quelle), démarrée après le premier rendu, fermée avec la fenêtre.
- **Répartiteur** (`Pont/Repartiteur.cs`) : reçoit `{ appel, nom, args }`, joint la
  méthode statique `[JSInvokable("<NomEcran>.<Methode>")]` trouvée par réflexion
  (attribut du projet, même nom que celui de Blazor : les ponts n'ont pas changé),
  convertit les arguments en JSON (mêmes règles que Blazor, compte exact), répond
  `{ reponse, valeur | erreur }`. Après un rappel et à chaque changement venu
  d'ailleurs, il renvoie la racine **si son JSON a changé**.
- **Côté React** : `src/main.ts` (entrée, `wwwroot/app/rig-iles.js`),
  `src/racine.tsx` (`demarrer` : monte la racine, la re-rend à chaque envoi, écrit
  toute erreur dans la page au lieu de la laisser blanche), `src/fenetre/Bords.tsx`
  (les 8 bandes de `Main.razor`, `onMouseDown` → rappel `bord` →
  `FenetreInterop.Redimensionner`), `src/pont.ts` (`appeler`, `ecouter`, `rappel`).
  Tests : `src/test/faux-pont.ts` joue le vrai transport (aller-retour JSON,
  numéros d'appel) ; `racine.test.tsx`, `pont.test.ts`, `iles.test.tsx`.
- **Développement** : `dev.ps1` lance `npm run dev` (Vite) sur un port libre, attend
  sa réponse, pose `RIGV3_VITE` et lance `dotnet watch` : la fenêtre (Debug,
  localhost seulement) charge la page depuis Vite, qui reprend un `.tsx` à chaud.
  `vite.config.ts` sert alors **le même** `wwwroot/index.html`, module construit
  remplacé par `src/main.ts`, et `wwwroot` en dossier public. Fermer l'appli arrête
  `dotnet watch` et Vite.
- **Construction** : `ConstruireWeb` / `CopierWeb` sont accrochées à la copie vers
  `bin\` (plus aux fichiers statiques de Razor) ; `wwwroot` est copié dans la
  sortie et servi de là.
- **Preuves** (bureau caché, `%TEMP%\lot3-blazor-outils\`) : le parcours du lot 2
  (30 états, onglet arraché compris) et un parcours de redimensionnement des trois
  fenêtres, rejoués sur l'exe Blazor (main `099d280`) et sur celui-ci : identiques
  au pixel, sauf l'anneau animé « Hors délai légal » et un survol en transition —
  écarts qu'on retrouve, aux mêmes endroits, entre deux lancements du même exe
  Blazor. Le glisser d'une bande de bord n'est pas pilotable sur un bureau caché
  (boucle native de Windows) : même résultat avant/après ; la taille est donc
  changée par `SetWindowPos` pour la preuve.

## Commandes

| Commande (dans `web/`) | Effet |
|---|---|
| `npm run dev -- --port <n>` | serveur Vite à chaud (lancé par `dev.ps1`, qui choisit le port et le passe à la fenêtre) |
| `npm run build` | construit `wwwroot/app/rig-iles.js` (fait aussi par `dotnet build`) |
| `npm run watch` | reconstruit à chaque enregistrement ; une appli lancée HORS `dev.ps1` se recharge seule (elle surveille `wwwroot`) |
| `npm run typecheck` | `tsc --noEmit`, mode strict (fait aussi par `compiler.ps1`) |
| `npm test` | vitest (fait aussi par `tests.ps1`, banc `WebVitest`) |
| `npm run comparer -- a.png b.png [--haut px]` | compare deux captures pixel par pixel |

Avec `dev.ps1`, un `.tsx` modifié est repris **à chaud** par le serveur Vite dans
la fenêtre ouverte : rien à lancer à côté.

## Ajouts du lot 1 (écran générique, plan « les 125 écrans manquants du menu »)

Une procédure du menu qui n'a pas son écran à part se décrit en **données**, sans React :

- **Le descripteur** : `Pont/EcransGeneres/<Verbe>.cs`, une classe `IDomaineEcrans` par verbe
  qui renvoie des `DescripteurEcran`. `Descripteur.cs` est le modèle, `Ouvrir.cs` l'exemple.
  `CatalogueGenere` les trouve par réflexion : rien d'autre à éditer.
- **Le contenu** se fonde sur la fiche RIG v2 de la procédure (`proc_<code>.md`, « Détail OPE »
  faisant foi) : les étapes deviennent les marches, les règles les consignes, les contrôles les
  messages. Les lignes sont une démonstration anonyme (6 à 15).
- **Le moteur** : `src/ecrans/EcranGenere.tsx` met le descripteur en page dans le style « Proue »
  de Commandes web. Il garde son état en React : aucun geste ne passe par le pont.
- **L'aiguillage** : la branche par défaut de `src/plan/Aiguillage.tsx` monte `EcranGenere` quand
  la procédure porte un descripteur, sinon `EcranNonMaquette`.
- **Les règles** : les états qui portent les gestes sont `AFaire`, `EnCours` et `Validee` ; le
  titre est le libellé du menu. `.\tests.ps1 EcransGeneres` contrôle tout cela.

## La 3D : le carnet Jarvitel (conv-2629, 16/12/2026)

`src/ecrans/carnet/` dessine le carnet en système solaire : une planète par écran de RIG, une lune
par demande, l'anneau de la demande la plus pressée. C'est le seul écran qui emploie **three.js**.

- **Chargé à la demande.** `Ciel.tsx` importe `scene.ts` par `import()` : three.js part dans son
  propre morceau (`wwwroot/app/scene-<empreinte>.js`, 660 Ko), lu à l'ouverture du carnet. Un
  `import` ordinaire de `three` ailleurs le remettrait dans `rig-iles.js`, donc dans toutes les fenêtres.
- **React garde la main.** Planètes et lunes sont de vrais boutons posés par React ; `scene.ts` ne
  fait que les déplacer et peindre derrière. Sans WebGL, les mêmes boutons se rangent à plat
  (`data-plat`) : les tests (jsdom) jouent ce chemin-là.
- **Cadence.** Pleine vitesse pendant un geste, 30 images/s au repos, une douzaine en bureau à distance
  (`distant`, `Pont/EcranJarvitel.cs`), arrêt quand la fenêtre n'a plus le focus. Mesuré en session
  à distance, 1500 × 900, carte Intel UHD 730 : 63 à 66 images/s pendant un geste.
- **Placement** (`placement.ts`) : calcul pur, testé ; aucun nom ne doit en toucher un autre.

## Les enveloppes des éditions (conv-2687, 17/12/2026 ; « 4 · Glisser pour cacheter », conv-2693, 18/12/2026)

Le panneau des éditions a trois choix : **Documents**, **Destinataires** (le tableau) et **Enveloppes**, une scène 3D sur la Terre de
« la ligne du jour » : à gauche les enveloppes à traiter, en escalier par envoi (LRAR, LR, Simple, Courriel), au centre l'ouverte et ses
documents en arc, à droite la pile des cachetées. « Cacheter » (ou Entrée) cachette l'ouverte et ouvre la suivante ; Ctrl+Z rouvre la
dernière ; glisser une enveloppe de gauche sur la pile la cachette sans l'ouvrir, la tirer de la pile vers la gauche la rouvre. Un clic
sur un document l'ouvre en page entière (← → et la molette passent au voisin, Échap le repose). Le tableau n'a pas changé.

| Quoi | Où |
|---|---|
| ranger les lignes en enveloppes, dire laquelle passe ensuite | `src/plan/enveloppes/modele.ts` (calcul pur, testé) |
| les textes, les boutons, l'état | `Enveloppes.tsx` et `Enveloppes.css` |
| le dessin : mouvements, cire, glisser, textes posés en perspective | `scene.ts`, chargé à l'ouverture du mode ; `objets.ts` (formes, papier), `terre.ts` (le fond), `surCoins.ts` |
| les canaux, partagés avec le tableau | `src/plan/canauxEdition.tsx` |

- **Cacheter est un repère de relecture**, gardé par la page tant que l'affaire reste ouverte : rien ne part au C#. Une ligne changée depuis rouvre son enveloppe.
  Le mode d'envoi, le modèle du courriel, retirer et rétablir sont les gestes du tableau, sur les mêmes lignes.
- **Elles ne s'envolent que sur un envoi réussi** (`DossierVue.EditionsEnvois`, compté par `Pont/PlanTravailEditions.cs`) : jamais sur la
  démonstration, où rien ne part.
- **Une feuille est un schéma** : titre, affaire, destinataire et envoi sont vrais ; le texte du courrier n'est pas connu ici, ce sont des traits gris.
- **Les couleurs** : l'accueil et le carnet coupent la conversion de couleurs de three.js pour toute la page ; `lin()` (objets.ts) la refait.
- **Sans WebGL** (et dans les tests), les mêmes boutons à plat, et un clic cachette.

Voir et essayer, depuis `web/` : `node outils/planche-enveloppes.mjs` joue chaque geste à la souris dans un Chrome invisible et garde
une image par scène (`--seul glisser,envoi`, `--taille 1100x640`, `--fluide`). Un texte de l'interface (l'étiquette comprise) sous 13 px **à l'écran**, perspective comprise, hors de sa boîte ou sous un
bandeau, un bouton qui sort de son cadre ou en chevauche un autre, fait échouer la scène (les scènes `plat*` jouent l'affichage sans 3D) : après une retouche d'`Enveloppes.css`, la jouer aussi avec `--taille 820x560`. Chaque scène écrit aussi la plus petite taille affichée des textes portés par un
objet (`nom`, `cap`) et de l'étiquette.

## Le nouvel accueil (conv-2630, 16/12/2026)

- **Deux accueils.** `composants/Accueil.tsx` monte le nouveau (`accueil/nouveau/`) quand la vue porte `nouveau`, sinon
  l'ancien (menu de gauche, tuiles), resté entier. L'agent choisit dans les réglages de l'accueil (bouton « Apparence », « Ancien accueil »,
  `AccueilEtat.AncienAccueil`, qui le suit d'un poste à l'autre).
- **Qui fait quoi.** `Pont/NouvelAccueil.cs` range ce que `SessionAccueil` relève déjà ; `operations.ts` en fait les boutons du
  dock (fonctions pures) ; `NouvelAccueil.tsx` pose la page, `Dock.tsx` le dock et ses volets, `Widgets.tsx` le milieu ; la feuille est
  `wwwroot/rig-nouvel-accueil.css`, en unités `--na-u` : la page entière suit la taille de la fenêtre.
- **La boîte à outils** (conv-3082), au bout du dock : Apparence, et l'écran des scanners et imprimantes, dans un seul volet (`boiteAOutils`,
  `operations.ts`). Un outil de plus : sa ligne là, son objet dans `OBJETS_OUTILS`. Le bouton des scanners en haut à droite n'existe plus.
- **Un thème = un fond et des couleurs.** Un thème ajouté à `ThemesRig` doit recevoir son fond (`fond/themes.ts`)
  et son habit (`nouveau/habits.ts`) : `themes.test.ts` et `habits.test.ts` sont rouges sinon, et mesurent les contrastes.
- **Une alerte ajoutée au catalogue** a besoin d'un nom court (`NouvelAccueil.NomsCourts`) : `tests/NouvelAccueilCheck` le dit.
  Le même banc, lancé avec `--vue <fichier>`, écrit la vue en JSON pour regarder la page dans un navigateur.

### La grille de widgets (conv-2689, 17/12/2026)

Au milieu de l'accueil : douze colonnes, six lignes, jamais de défilement. Tirer un widget le déplace, tirer
un bord ou un coin l'agrandit, et ses voisins s'écartent pendant le geste.

| Quoi | Où |
|---|---|
| le rangement (fonctions pures), les grilles de départ par métier | `nouveau/grille.ts` |
| la souris, le clavier, les menus, le pense-bête et son rappel | `nouveau/Widgets.tsx` |
| ce que montre chaque widget selon sa taille | `WIDGETS`, dans `nouveau/contenus.tsx` |
| ce que lisent délais, audiences, ordonnances, collègues, arrivées | `Pont/WidgetsAccueil.cs`, par les lectures des écrans existants |
| les alertes : celles de la tuile « A traiter », et leur repli | `Familles`, dans `Pont/NouvelAccueil.cs` ; `AccueilEtat.CategoriesRepliees`, commun aux deux accueils |
| les tâches de l'agent : ses demandes qui attendent un geste | `Serveur/Socle/EcransMain/LectureTaches.cs` (la règle et ses sources RIG v2 y sont dites) |
| la grille, la note et les tâches cochées de l'agent | `GrilleAccueil`, dans `AccueilEtat.cs` (préférence `Grille`) |
| les comptes : le total, sa liste par famille, les pastilles du dock | `Serveur/Socle/EcransMain/LectureAlertes.cs`, lus par `Pont/ComptesAlertes.cs` |

- **Le total « dossiers attendent »** ouvre tout ce qui attend, famille par famille (`nouveau/EnAttente.tsx`) : certains types n'ont pas d'écran
  dans le dock.
- **D'où viennent ces comptes** : des requêtes de RIG v2 (`COMMUN_RIG.dbo.DESCRIPTION_ALERTE`), aux noms de la base V3, une par alerte du
  catalogue (`CatalogueAlertes.Types`). Comme dans RIG v2, une alerte limitée à certains greffes ne se montre pas ailleurs. `LectureAlertes.cs`
  dit lesquelles ne se comptent pas encore et pourquoi ; elles ne s'affichent pas.
- **Quand ils sont lus** : à l'ouverture, puis chaque minute ; une seule lecture par greffe, partagée entre ses accueils (`ComptesPartages`).
  Une requête en échec ou trop lente n'emporte pas les autres. Le serveur ne répond plus : les derniers comptes restent, avec leur heure.
  Aucun chiffre d'exemple sous un serveur ; sans serveur, la démonstration est marquée « exemple ».
- **Ajouter une alerte** : sa requête d'origine dans `tests/EcransMainBaseCheck/Jeux/alertes-rigv2.json`, la nôtre dans `LectureAlertes.Requetes`,
  ses lignes dans `Jeux/alertes.sql`. Le banc joue les deux ; `EcransMainBaseCheck.exe alertes-copie` les compare sur la copie de RIG_DEV.
- **Rien d'orphelin** : `styles.test.ts` refuse un style sans composant, une classe sans style et une couleur que personne ne lit.
- **Ajouter un widget** : son entrée dans `WIDGETS`, sa ligne dans `LUS` (Widgets.tsx), son objet dans `dessins.tsx`, son nom
  dans `GrilleAccueil.Widgets`.
- **Les objets** (conv-3057) : un par carte, un par bouton du dock (`illustrationsDock.tsx`), des images de `wwwroot/objets/<jeu>/`.
  `outils/decouper-objets.py` les découpe dans une planche, au même poids à l'œil. `dessins.test.tsx` refuse une carte sans image
  et une image sans carte, dans chaque jeu.
- **Les jeux d'icônes** (conv-3066) : vingt-huit, choisis dans la popup des thèmes, sept par ligne ; comme un fond : un clic le garde,
  le panneau reste entier et la barre du bas visible sous lui (`AccueilEtat.Icones`, geste « icones », qui suit l'agent). Leur taille a sa jauge à côté de celle des textes, de 50 à 200 %
  (`tailles.ts`). Une carte borne ces tailles à sa place (`carte.ts`), la barre du bas passe sur deux rangées (`Dock.tsx`), la grille défile au-delà de
  120 %. Après une retouche : `npm run fonds -- --themes dunes --gestes outils/gestes-tailles.json --textes 200 --dessins 200`, puis 50 et 50. La liste et leurs couleurs sont dans `jeux.ts` : un jeu
  prend les couleurs du thème (`teinte.ts`). Les dix derniers, sobres, sont plats et sans ombre (`sansOmbre`, conv-3324). Six sont des dessins en traits, refaits par
  `node outils/icones-anciennes.mjs` ; les autres viennent de ChatGPT, leurs consignes sont dans `outils/planches-icones.md`.
  Ajouter un jeu : son dossier, sa ligne dans `JEUX`, ses matières dans `MATIERES` et son code dans `AccueilEtat.JeuxIcones`. Les
  gestes se jouent avec `npm run fonds -- --themes dunes --reglages --gestes outils/gestes-icones.json`.
- **Une icône sur chaque titre** (conv-3290) : un titre, une section ou un intertitre s'écrit `<Intitule className="rig-kicker">Dates</Intitule>`
  (`src/composants/Vignette.tsx`), jamais dans une balise nue. Le mot du titre choisit le dessin (`sujets.ts`) : un même sujet a la même icône
  partout. `Vignette.test.tsx` refuse un titre du menu, d'un écran généré ou d'un écran écrit à la main sans sujet connu.
- **Le jeu habille toute l'application** : `ThemeRig` le pose sur `<html>` (`data-rig-icones`), `apparence.ts` le lit. Un onglet montre
  l'image de son bouton (`illustrationsBarre.tsx` ; l'or a ses dessins à 20 px). L'icône d'une vue (`IconeMenu` avec `operation` ou
  `ecran` : volets du dock, favoris, menu de gauche, recherche) garde son trait et prend la matière du jeu : sa recette est dans
  `src/accueil/vues.ts`, les couleurs dans `nouveau/matieres.ts`. Une vue neuve : son icône dans `IconeMenu.tsx`, sa recette dans
  `RECETTES` ; les tests réclament les deux. `npm run fonds -- --themes dunes --vue <json> --gestes outils/gestes-vues.json` les montre.
- **Une icône se prend dans `IconeMenu` (`dessin="corbeille"`), jamais dessinée sur place** (conv-3361) : c'est ce qui lui fait suivre le jeu
  choisi. Les pièces ont `IconePiece`. Seuls les signes (croix, chevron, coche, plus, flèche) restent au trait ; `iconesDuJeu.test.ts` les compte.
- **Le ressort** (conv-2894) : le widget tenu se soulève et penche, les voisins et le widget lâché dépassent un peu leur place puis
  s'y posent. Quand un rangement change l'ordre de lecture, `Rangement` (Widgets.tsx) rejoue le mouvement du widget que React
  déplace dans la page : sans lui, il sautait à sa place et rejouait son arrivée.
- **Vérifier** : `grille.test.ts` joue tous les gestes possibles de chaque grille de départ ; le glisser se joue à la vraie souris avec
  `npm run fonds -- --themes sakura --gestes outils/gestes-grille.json` (une image par étape), et `--vue <json>` montre la vue qu'écrit
  `NouvelAccueilCheck.exe --vue <json>`. Le mouvement se mesure image par image avec `--gestes outils/gestes-ressort.json` :
  soulevé quand on le tient, dépassement puis arrêt pile pour le widget lâché et ses voisins, un objet sur chaque widget.

## « Modèles de courriers » : le dock (conv-3082, 22/12/2026)

L'accueil, appliqué à un écran de travail : la recherche en haut, la lettre au milieu entre des cartes à objet, dix familles dans la barre du bas.

| Quoi | Où |
|---|---|
| la logique de l'écran et son dessin | `src/ecrans/EcranModelesCourriers.tsx` |
| les cartes, les gestes (un objet et son nom), les lignes de modèles | `src/ecrans/modelesCourriers/Cartes.tsx` |
| la barre des familles et son volet | `src/ecrans/modelesCourriers/BarreFamilles.tsx` |
| la famille d'un modèle, déduite de son nom et de son code | `src/ecrans/modelesCourriers/familles.ts` |
| les formes, en unités `--mc-u` | `src/ecrans/modelesCourriers/habit.ts` |

- **Jamais de conteneur de taille autour de la lettre** (`container-type`, `cqw`, `cqh`) : `page.ts` mesure la feuille ligne à ligne, et chaque
  mesure recalcule alors tous les styles. Ouvrir une lettre figeait la page de 6 à 20 s. L'unité vient donc de la fenêtre ; `habit.test.ts` le garde.
- **Le fond** : `FondTheme` avec `fige`, une seule image, pour les thèmes sans tableau ; les autres ont déjà leur peinture. Il monte sous les onglets.
- **Ses objets**, et ceux de la boîte à outils de l'accueil : seize dessins de plus dans CHAQUE jeu d'icônes, tous faits par
  `node outils/icones-anciennes.mjs` (liste `COMMUNS`). Un jeu de ChatGPT garde ses images ; ceux-ci y sont dessinés dans ses matières
  (`STYLES_COMMUNS`). Un objet de plus : son dessin dans `COMMUNS`, ses deux
  tons dans `DUO` et `VIVES`, puis `node outils/icones-anciennes.mjs tous <nom>`. `dessins.test.tsx` refuse une image qui manque ou qui ne sert pas.
- **Le voir sans compiler**, sur les vraies lettres du serveur de développement, dans autant de thèmes qu'on veut, gestes joués à la vraie souris (rien
  ne s'enregistre) :

      npm run fonds -- --page planche-courriers.html --themes orange,abysses --icones relief --taille 1500x900 --serveur http://127.0.0.1:5080 --compte ADMINISTRATEUR --gestes outils/gestes-courriers.json

  Un autre écran se montre pareil : une page sur le modèle de `outils/planche-courriers.tsx`, qui dit `window.prete = true` quand elle est prête.

## Les vingt tableaux vivants de l'accueil (conv-2681, 17/12/2026)

Vingt thèmes posent derrière le nouvel accueil une **peinture animée** : dix de jour, dix de nuit. Les neuf premiers
thèmes gardent leur fond calculé (`matieres.ts`).

| Quoi | Où |
|---|---|
| la peinture et son relief | `wwwroot/fonds/<theme>.webp` (1672 × 941) et `<theme>-relief.webp` |
| ce qui bouge, et de combien | `Vie`, dans `src/accueil/fond/themes.ts` |
| le moteur : relief sous la souris, eau, vent, or, étoiles, pétales | `src/accueil/fond/tableau.ts` |
| les couleurs du nouvel accueil | `PALETTES`, dans `src/accueil/nouveau/habits.ts` |
| les couleurs du reste de l'application | **calculées** depuis la palette, par `src/accueil/nouveau/charte.ts` |
| la liste proposée à l'agent | `ThemesRig`, dans `AccueilEtat.cs` |

Les peintures ont été générées avec ChatGPT, sans texte, sans personnage et sans ville. Leur relief est estimé par Depth
Anything V2 ; l'eau et l'or y sont repérés à la main, peinture par peinture.

Commandes, depuis `web/` :

    npm run charte                                  repose les couleurs calculées dans rig-charte.css
    npm run fonds -- --vignettes                    refait les vignettes du panneau des réglages
    npm run fonds -- --accueil --themes laque       capture le vrai accueil dans un Chrome invisible (voir l'en-tête)
    python outils/relief-tableaux.py laque          refait un relief

**Ajouter un tableau** : la peinture dans `wwwroot/fonds/`, ses zones dans `outils/relief-tableaux.py`, sa vie dans
`themes.ts`, sa palette dans `habits.ts`, sa ligne dans `AccueilEtat.cs`, son code dans `rig-listes.css` (jour) ou
`rig-palette.css` (nuit). Puis les quatre commandes. Les tests nomment ce qui manque.

## La page d'un dossier du greffe : d'où viennent ses données (plan-000b8029, 17/12/2026)

Avec un serveur, un numéro ouvert depuis l'accueil (« Mes tâches du jour », « Délais à tenir »), l'écran Demandes ou la recherche
montre ce que la base du greffe a rendu, et rien de la démonstration. Ce qui n'est pas encore lu, absent de la base ou en panne se
dit dans la page (« lecture… », « non renseigné », le motif). Sans serveur, la démonstration reste, marquée « exemple ».

| Ce que la page montre | Lu par (serveur) | Posé dans la page par |
|---|---|---|
| ce qu'est le numéro, **lu en base** : dossier RCS, sinon procédure collective, instance ou inscription | `LectureDossier.cs`, puis `LectureDossierJudiciaire.cs` | `Pont/DossierDuGreffe.cs` (`Reel(numero)`), `Pont/DossierDuGreffeJudiciaire.cs` |
| l'identité et l'extrait Kbis d'un dossier RCS | `LectureDossier.cs`, `LectureExtraitKbis.cs`, `ComposeurExtraitKbis.cs` | `Pont/DossierDuGreffe.cs`, `Pont/ApercuKbisDossier.cs` |
| « Informations du dossier » | `LectureInformationsDossier.cs` | `Pont/DossierDuGreffeInformations.cs` |
| les pièces, leur historique, le document qui s'ouvre | `LecturePiecesDossier.cs` (le fichier : la route des éditions) | `Pont/DossierDuGreffePieces.cs` |
| les éditions en attente | `Contrats/Socle/EditionsAttente.cs` | `Pont/PlanTravailEditions.cs` |
| une procédure collective, une instance, une inscription : le bandeau, la branche « Judiciaire » (décisions, événements, GED), le lien vers le dossier RCS du débiteur | `LectureDossierJudiciaire.cs` | `Pont/DossierDuGreffeJudiciaire.cs` ; le lien est une puce `ChampSommaireVue.ouvre` (`plan/Visionneuse.tsx`) |

Les lectures sont dans `Serveur/Socle/EcransMain/`, chacune avec ses sources RIG v2 citées. Une tâche peut porter un numéro qui
n'est pas celui d'un dossier RCS (une « Admission créance » porte celui de la procédure collective) : la page ne décide jamais sur
la forme du numéro. Vérifier : `tests/DossierReelCheck` (la page, aucun texte de la démonstration) ; sur les données de
développement, `EcransMainBaseCheck.exe dossier-copie`, `informations-copie`, `pieces-copie` et `judiciaire-copie` (face à un
SELECT de RIG v2 sur la copie ; le dernier ouvre aussi chaque tâche et chaque délai de quatre agents par le vrai serveur).

## Tout faire depuis un dossier (conv-3132, 23/12/2026)

Demande des greffes : la page du dossier est le centre, on y fait tout sans repasser par l'accueil ni par sa barre du bas. Le bouton
« Toutes les actions » de l'entête, ou la touche `+`, ouvre `src/plan/ToutesActions.tsx` : les actions de la barre, les écrans qui
s'ouvrent sur CE dossier, puis le reste du greffe (`Pont/PlanTravailToutesActions.cs`, les entrées de `MenuAccueil`). Un écran choisi garde
la puce « ← Dossier » ; fermer son onglet ramène au dossier.

- **Un écran neuf y est déjà** : le panneau lit le menu. `Pont/EcranSurDossier.cs` décide s'il s'ouvre SUR le dossier, d'après ce que son
  descripteur promet : l'indication de sa recherche (« un numéro de gestion », « un numéro de rôle », « une PC »), ou le champ de sa saisie
  (« Numéro de gestion », « N° de PC »). Écrire ces textes justes suffit ; `tests/ToutesActionsCheck` tient la règle.
- **Un écran généré** lit `DossierDeLEcran` (`formes/commun.tsx`) : sa recherche part de `useTexteDeDepart()`, une saisie de
  `useSaisiesDeDepart()`, et la fiche unique du dossier s'ouvre d'elle-même. Rien pour ce dossier : la liste le dit
  (`useRienPourLeDossier`) et propose la liste entière.
- **Un écran fait main** reçoit `dossier` par l'aiguillage et part de `useRepere('recherche', dossier?.numero ?? '')`. Un écran qui ne
  désigne pas un dossier le reçoit nul (`ContexteDossierVue.Vise` faux) : il n'en garde que le retour.
- **Une saisie se garde par dossier** : la même saisie ouverte pour un autre dossier est une autre saisie.

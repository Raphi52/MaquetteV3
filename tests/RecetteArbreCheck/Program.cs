using System.Text.RegularExpressions;
using RigV3Desktop;

// Banc de controle du MODE TACHE vu depuis l'arbre (demande du 17/09/2026,
// affinements A/B/D/E/F). La preuve tenue ici est la PRESENCE DE LA PIECE
// dans l'arbre : une piece que la recette nomme reste visible, une piece
// qu'elle ne nomme pas se replie, et « Afficher tout le dossier » la rend.
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

var racineSrc = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
// Lot 2 du passage a React (19/11/2026) : le @code de Home.razor vit dans
// Pont/PlanTravail.cs ; le mode tache se dessine dans web/src/plan/Tache.tsx,
// l'arbre et sa colonne dans web/src/plan/Visionneuse.tsx.
var vue = File.ReadAllText(Path.Combine(racineSrc, "Pont/PlanTravail.cs"))
          + File.ReadAllText(Path.Combine(racineSrc, "Pont/PlanTravailVue.cs"));
var tacheTsx = File.ReadAllText(Path.Combine(racineSrc, "web/src/plan/Tache.tsx"));
var visionneuseTsx = File.ReadAllText(Path.Combine(racineSrc, "web/src/plan/Visionneuse.tsx"));
// PORTE EN REACT (lot 6, 19/11/2026) puis CLASSEUR (/draft « Chronologie », meme jour) :
// l'arbre se dessine dans web/src/composants/ClasseurArbre.tsx (ArbreGedNoeud.tsx retire)
// et le chemin se calcule dans Pont/ArbreGedNoeud.cs, EXECUTE ci-dessous.
var noeudVue = File.ReadAllText(Path.Combine(racineSrc, "web/src/composants/ClasseurArbre.tsx"));
var css = File.ReadAllText(Path.Combine(racineSrc, "wwwroot/rig-accueil.css"));

var deno = RecettesTaches.Deno;
var arbre = ArbreDemo.Racine("2026B01067", "AMIENS BILLARDS", "109 678 235");
string[] domaines = ["RCS", "JUD"];

// Parcours de l'arbre AVEC la recette donnee : ce que l'ecran montrerait.
IEnumerable<NoeudGed> Visible(RecetteTache? recette)
{
    var pile = new Stack<NoeudGed>();
    pile.Push(arbre);
    while (pile.Count > 0)
    {
        var n = pile.Pop();
        foreach (var e in AccesGed.EnfantsVisibles(n, domaines, null, null, recette))
        {
            yield return e;
            pile.Push(e);
        }
    }
}
bool Presente(RecetteTache? r, string libelle)
    => Visible(r).Any(n => n.Libelle.Contains(libelle, StringComparison.OrdinalIgnoreCase));

// --- A. Le filtre descend A LA PIECE
Exiger(deno.PiecesAttendues.Length > 0, "A : la recette DENO nomme les pieces qu'elle garde");
Exiger(Presente(deno, "Avis BODACC"), "A : une piece NOMMEE par la recette reste dans l'arbre");
Exiger(!Presente(deno, "Piece d'identite du president"),
    "A : une piece NON nommee se replie (avant, tout le dossier restait visible)");
Exiger(!Presente(deno, "Certificat d'inscription"),
    "A : une piece non nommee d'une branche GARDEE se replie aussi");
Exiger(Presente(deno, "Extrait Kbis"), "A : la piece de reference du dossier reste visible");
Exiger(Presente(deno, InformationsDossier.LibelleNoeud),
    "A : la fiche du dossier -- qui porte les champs -- n'est jamais repliee");
Exiger(Presente(null, "Piece d'identite du president"),
    "A : « Afficher tout le dossier » (recette nulle) rend la piece repliee");
Exiger(deno.GardePiece("Avis BODACC - immatriculation") && !deno.GardePiece("Document numerise"),
    "A : GardePiece tranche sur le libelle de la piece");
// 17/09/2026 : la recette Dirigeant NOMME desormais ses pieces (elle etait la
// seule a laisser tout le dossier a l'ecran). Le comportement de repli « sans
// pieces nommees » reste couvert, mais sur une recette CONSTRUITE ici : le
// controle ne depend plus du fait qu'une recette reelle soit restee incomplete.
Exiger(RecettesTaches.Dirigeant.PiecesAttendues.Length > 0,
    "A : la recette Dirigeant nomme aussi les pieces qu'elle garde");
var sansPieces = RecettesTaches.Dirigeant with { PiecesGardees = null };
Exiger(sansPieces.PiecesGardees is null && sansPieces.GardePiece("n'importe quelle piece"),
    "A : une recette qui ne nomme aucune piece garde le comportement d'avant");

// --- E. Cochage DERIVE d'une preuve : la presence de la piece
var effets = deno.EffetsObligatoires;
Exiger(effets.Count(e => e.Piece.Length > 0) >= 3,
    "E : les effets publies declarent la piece qui les atteste");
bool PiecePresente(string motif) => Presente(null, motif);
Exiger(deno.EffetAtteste("bodacc", PiecePresente),
    "E : l'effet BODACC se coche seul -- son avis est depose dans l'arbre");
Exiger(!deno.EffetAtteste("inpi", PiecePresente),
    "E : l'effet INPI reste decoche tant qu'aucun accuse n'est depose");
Exiger(!deno.EffetAtteste("notif-secondaire", PiecePresente),
    "E : un effet sans piece attestante ne se coche jamais tout seul");
Exiger(vue.Contains("EffetAtteste"), "E : la vue lit le cochage derive, pas seulement l'etat clique");
Exiger(tacheTsx.Contains("checked={e.coche} disabled={e.atteste}") && vue.Contains("var atteste = EffetAtteste(e);"),
    "E : une case prouvee n'est plus cochable a la main");

// --- F. Une etape de la checklist PILOTE le filtre
var cible = deno.PourEffet("inpi");
Exiger(cible.GardePiece("Accuse INPI du 17/09/2026") && !cible.GardePiece("Avis BODACC - immatriculation"),
    "F : cliquer un effet restreint l'arbre aux pieces de CET effet");
Exiger(ReferenceEquals(deno.PourEffet("notif-secondaire"), deno),
    "F : un effet sans piece ne change rien au filtre");
Exiger(vue.Contains("EffetCible"), "F : la vue porte l'effet choisi comme filtre de l'arbre");

// --- D. La tache n'est plus dans la colonne de l'arbre : l'arbre ne bouge plus d'un pixel.
// 17/09/2026 : les effets passaient en pied de colonne. 04/12/2026 (conv-2369, « les taches je
// veux plus les voir dans le treeview ») : la tache entiere se deroule sous la pastille de
// l'entete, AVANT la colonne de l'arbre dans le balisage.
var posTache = visionneuseTsx.IndexOf("<TacheDossier", StringComparison.Ordinal);
// La colonne porte aussi la portee des panneaux depuis le 19/12/2026 (« rig-vged__arbre rig-panneau », plan-206476cf) : le
// banc cherche sa classe en tete de l'attribut, pas l'attribut entier.
var posArbre = Regex.Match(visionneuseTsx, @"<div className=""rig-vged__arbre[ ""]").Index;
Exiger(posTache > 0 && posArbre > posTache
       && visionneuseTsx.IndexOf("className=\"rig-vged__defauts-liste\"", StringComparison.Ordinal) is var posListe
       && posListe > 0 && posListe < posTache,
    "D : la tache est rendue dans la liste deroulee de la pastille, pas dans la colonne de l'arbre");
Exiger(tacheTsx.Contains("className=\"rig-tache__effets\"") && css.Contains(".rig-vged__defauts-liste .rig-tache"),
    "D : les effets de la tache sont dans sa section deroulee, qui a son style");

// --- B. Chemin or : le noeud courant et ses parents
// Dans le classeur, un parent est un intertitre (sous-dossier) ou l'en-tete d'une carte (rubrique).
Exiger(noeudVue.Contains("(l.chemin ? ' rig-classeur__it--chemin' : '')")
       && noeudVue.Contains("(r.chemin ? ' rig-classeur__tete--chemin' : '')"),
    "B : la ligne d'un parent du noeud courant porte la marque du chemin");
// Le chemin calcule par le pont, sur l'arbre de la tache DENO : la piece gardee
// est active, chacun de ses parents porte la marque, et elle seule.
var ouverts = AccesGed.NouveauxMasques();
foreach (var n in new[] { arbre }.Concat(arbre.Descendants())) ouverts.Add(n);
var avis = Visible(deno).First(n => n.Libelle.Contains("Avis BODACC", StringComparison.OrdinalIgnoreCase));
var vueTache = RigV3Desktop.Pont.ArbreGedNoeud.Vue(arbre, 0, ouverts, avis, domaines, null, null, null, deno, null, null,
                                                  new Dictionary<string, NoeudGed>());
IEnumerable<RigV3Desktop.Pont.LigneArbreVue> Lignes(RigV3Desktop.Pont.LigneArbreVue l)
    => new[] { l }.Concat(l.Enfants.SelectMany(Lignes));
var parents = new[] { arbre }.Concat(arbre.Descendants()).Where(n => n.Descendants().Any(d => ReferenceEquals(d, avis)))
                             .Select(n => n.Libelle).ToHashSet();
Exiger(Lignes(vueTache).Single(l => l.Actif).Texte == avis.Libelle
       && Lignes(vueTache).Where(l => l.Chemin).Select(l => l.Texte).ToHashSet().SetEquals(parents)
       && parents.Count >= 2,
    "B : le pont marque le chemin de la piece choisie, et seulement lui (execute)");
Exiger(!Lignes(vueTache).Any(l => l.Texte.Contains("Piece d'identite du president", StringComparison.OrdinalIgnoreCase))
       && Lignes(RigV3Desktop.Pont.ArbreGedNoeud.Vue(arbre, 0, ouverts, avis, domaines, null, null, null, null, null, null,
                                                    new Dictionary<string, NoeudGed>()))
              .Any(l => l.Texte.Contains("Piece d'identite du president", StringComparison.OrdinalIgnoreCase)),
    "A : l'arbre RENDU par le pont replie la piece non nommee, et la rend sans recette (execute)");
// Le classeur marque le chemin en GRAS (intertitre, onglet de l'intercalaire) ; la piece
// choisie est en gras sur un fond neutre (.rig-classeur .rig-arbre__ligne--actif, sans or
// depuis le 03/12/2026, conv-2328 : la couleur est celle de l'intercalaire).
Exiger(Regex.IsMatch(css, @"\.rig-classeur__it--chemin \{[^}]*font-weight: 700")
       && Regex.IsMatch(css, @"\.rig-classeur__tete--chemin \.rig-arbre__texte \{[^}]*font-weight: 700")
       && Regex.IsMatch(css, @"\.rig-classeur \.rig-arbre__ligne--actif \.rig-arbre__texte \{[^}]*font-weight: 700"),
    "B : la marque du chemin existe dans la charte (parents en gras, piece choisie en gras)");

Console.WriteLine();
Console.WriteLine(echecs.Count == 0
    ? "VERT : mode tache -- filtre a la piece, chemin, effets en pied, cochage prouve."
    : $"ROUGE : {echecs.Count} point(s) en echec.");
return echecs.Count == 0 ? 0 : 1;

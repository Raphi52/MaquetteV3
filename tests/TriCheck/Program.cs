using System.Collections;
using System.IO;
using System.Reflection;

// Garde-fou du TRI DES GRILLES (16/09/2026).
//
// Constat mesure avant ce banc : 32 des 35 ecrans ne contenaient ni Trier ni
// OrderBy ; aucune grille ne se triait en cliquant son en-tete. Une grille de
// greffe qu'on ne peut pas ranger par date ou par nom passe pour une image.
//
// Ce banc ne lit pas le texte des fichiers : il CONSTRUIT l'ecran, clique le
// tri par reflexion et relit l'ordre reellement rendu.

internal static class Programme
{
    private const BindingFlags Prive = BindingFlags.NonPublic | BindingFlags.Instance;

    [STAThread]
    private static int Main()
    {
        var echecs = new List<string>();
        void Exiger(bool ok, string quoi)
        {
            Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
            if (!ok) echecs.Add(quoi);
        }

        var assemblage = typeof(RigV3Desktop.App).Assembly;

        // L'en-tete triable est un composant PARTAGE : une seule facon de trier
        // dans toute la maquette. Il est en React depuis le lot 6 (19/11/2026),
        // et seul depuis le retrait de Blazor : web/src/composants/EnteteTriable.tsx,
        // importe par les ecrans qui trient.
        var racineDepot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        var cheminEntete = Path.Combine(racineDepot, "web/src/composants/EnteteTriable.tsx");
        var importeurs = Directory.GetFiles(Path.Combine(racineDepot, "web/src/ecrans"), "*.tsx")
            .Where(f => !f.EndsWith(".test.tsx") && File.ReadAllText(f).Contains("from '../composants/EnteteTriable'"))
            .ToList();
        Exiger(File.Exists(cheminEntete) && File.ReadAllText(cheminEntete).Contains("export function EnteteTriable(")
               && importeurs.Count >= 1,   // 2 avant le retrait de « Mes affaires » (03/12/2026, conv-2336)
            $"le composant d'en-tete triable partage existe, et les ecrans qui trient s'en servent ({importeurs.Count})");

        // Les objets de grille exposent tantot des proprietes, tantot des champs
        // publics : lire l'un ou l'autre, sinon le banc mesurerait sa propre
        // maladresse et non le tri.
        static IComparable Membre(object o, string nom)
        {
            var t = o.GetType();
            var valeur = t.GetProperty(nom)?.GetValue(o) ?? t.GetField(nom)?.GetValue(o);
            return (IComparable)valeur!;
        }

        void Verifier(string nomEcran, string proprieteListe, string cle, Func<object, IComparable> lecture)
        {
            // Ecran PORTE EN REACT A SESSION (web/src/session.tsx, 19/11/2026) :
            // son etat et son tri ont quitte le .razor (devenu une coquille) pour
            // la classe Session<Nom> de Pont/<Ecran>.cs, avec les MEMES membres
            // (BasculerTri, la liste). C'est elle qu'on construit (Blazor, et ses
            // composants d'ecran, sont retires depuis le 19/11/2026).
            var session = nomEcran.StartsWith("Ecran", StringComparison.Ordinal)
                ? assemblage.GetType("RigV3Desktop.Pont.Session" + nomEcran["Ecran".Length..])
                : null;
            var type = session;
            if (type is null) { Exiger(false, $"{nomEcran} : ecran introuvable"); return; }
            var instance = Activator.CreateInstance(type, nonPublic: true)!;

            var basculer = type.GetMethod("BasculerTri", Prive);
            if (basculer is null) { Exiger(false, $"{nomEcran} : pas d'action de tri (BasculerTri)"); return; }

            var liste = type.GetProperty(proprieteListe, Prive | BindingFlags.Public);
            if (liste is null) { Exiger(false, $"{nomEcran} : liste {proprieteListe} introuvable"); return; }

            List<IComparable> Lire()
                => ((IEnumerable)liste.GetValue(instance)!).Cast<object>().Select(lecture).ToList();

            basculer.Invoke(instance, new object?[] { cle });
            var croissant = Lire();
            basculer.Invoke(instance, new object?[] { cle });   // deuxieme clic = sens inverse
            var decroissant = Lire();

            Exiger(croissant.Count > 2, $"{nomEcran} : la grille a des lignes ({croissant.Count})");
            Exiger(croissant.SequenceEqual(croissant.OrderBy(x => x)),
                $"{nomEcran} : un clic sur « {cle} » range la grille dans l'ordre");
            Exiger(decroissant.SequenceEqual(croissant.AsEnumerable().Reverse()),
                $"{nomEcran} : un second clic inverse l'ordre");

            // Ecran a session : le meme tri par le GESTE que le .tsx envoie au
            // clic sur l'en-tete, Agir(« BasculerTri », cle) — la colonne cliquee
            // arrive bien jusqu'a BasculerTri.
            if (session is not null)
            {
                var agir = type.GetMethod("Agir", Prive);
                Exiger(agir is not null, $"{nomEcran} : la session recoit les gestes de React (Agir)");
                if (agir is null) return;
                var parGeste = Activator.CreateInstance(type, nonPublic: true)!;
                var valeur = System.Text.Json.JsonSerializer.SerializeToElement(cle);
                List<IComparable> LireGeste()
                    => ((IEnumerable)liste.GetValue(parGeste)!).Cast<object>().Select(lecture).ToList();
                agir.Invoke(parGeste, new object?[] { "BasculerTri", valeur });
                var croissantGeste = LireGeste();
                agir.Invoke(parGeste, new object?[] { "BasculerTri", valeur });
                Exiger(croissantGeste.SequenceEqual(croissant) && LireGeste().SequenceEqual(decroissant),
                    $"{nomEcran} : le geste « BasculerTri » envoye par React trie de meme, puis inverse");
            }
        }

        Verifier("EcranRequisitions", "CommandesWebVisibles", "Recue", o => Membre(o, "Recue"));

        Console.WriteLine();
        Console.WriteLine(echecs.Count == 0 ? "TriCheck : vert." : $"TriCheck : {echecs.Count} echec(s).");
        return echecs.Count;
    }
}

using System.Globalization;

// LA POSITION HORIZONTALE DANS LA COMPARAISON DES PAGES (lot 36 du plan-30d57fd7, 02/01/2027). Jusque-la, MiseEnPage (DocumentsWordLot2.cs) ne comparait que page, hauteur et texte : une partie sans
// avocat imprimee 1 cm trop a droite (3801_CONVOC_CX) sortait « identique » deux fois sur trois.
internal static partial class Programme
{
    /// <summary>La place d'un paragraphe sur la largeur de la page, en points depuis le bord gauche : son debut (retrait, alignement) et sa fin (coupe de ses lignes) ; la marge gauche de sa cellule.</summary>
    private readonly record struct Largeur(double Debut, double Fin, double MargeDeCellule)
    {
        /// <summary>Un paragraphe sans texte ni image ne se voit pas : sa place ne se compare pas.</summary>
        public static readonly Largeur Invisible = new(double.NaN, double.NaN, 0);

        private const double Tolerance = 2;

        /// <summary>wdHorizontalPositionRelativeToPage, aux deux bouts de <paramref name="plage"/> (un paragraphe).</summary>
        public static Largeur Lire(dynamic plage)
        {
            dynamic debut = plage.Duplicate, fin = plage.Duplicate;
            debut.Collapse(1);
            fin.MoveEnd(1, -1);
            fin.Collapse(0);
            return new(Position(debut), Position(fin), (bool)plage.Information(12) ? Math.Round((double)plage.Cells.Item(1).LeftPadding, 1) : 0);
        }

        /// <summary>Le bord gauche de la zone de texte (marge ou cellule) sur la page, plus la place dans cette zone. Sur une plage, Information(5) ne rend QUE ce bord : le retrait et le centrage n'y sont
        /// pas (ils n'y sont que sur la selection ; 3801_CONVOC_CX 4449438, ligne en retrait de 28 points lue a 186,75 au lieu de 215,25, place du PDF).</summary>
        private static double Position(dynamic point) => Math.Round(Nombre((object)point.Information(5)) + Nombre((object)point.Information(7)), 1);

        private static double Nombre(object valeur) => Convert.ToDouble(valeur, CultureInfo.InvariantCulture);

        /// <summary>Ce que <paramref name="v3"/> a de decale ; null : a la meme place.</summary>
        public string? Ecart(Largeur v3)
        {
            if (double.IsNaN(Debut) || double.IsNaN(v3.Debut)) return null;
            if (Math.Abs(v3.Debut - Debut) > Tolerance) return $"commence à {Debut:0.#} pt du bord gauche dans RIG v2, à {v3.Debut:0.#} pt dans la V3";
            return Math.Abs(v3.Fin - Fin) > Tolerance ? $"finit à {Fin:0.#} pt du bord gauche dans RIG v2, à {v3.Fin:0.#} pt dans la V3" : null;
        }

        /// <summary>LE DECALAGE DES MODELES « .html », NOMME (editions.md) : Word ouvre le .doc de RIG v2 dans son mode 97-2003, ou un tableau deborde a gauche de la marge de sa cellule pour que son TEXTE
        /// soit au bord de la page ; il ouvre le .html de la V3 dans son mode actuel (15, qu'un .html ne peut pas choisir), ou c'est le BORD du tableau qui y est. Le texte d'un tableau y est donc plus a
        /// droite d'exactement la marge gauche de sa cellule (5,4 points, 3,5 sur les etats « RPT_ »). Ce decalage-la, et lui seul, est retire ici ; <paramref name="nomme"/> le dit.</summary>
        public Largeur SansTableauHtml(Largeur v2, out bool nomme)
        {
            nomme = MargeDeCellule > 0 && Math.Abs(Debut - v2.Debut - MargeDeCellule) <= 1 && Debut - v2.Debut > Tolerance;
            return nomme ? this with { Debut = Debut - MargeDeCellule } : this;
        }
    }

    /// <summary>Un modele « .html » : la place en largeur des paragraphes du corps que les deux documents ont en commun (le meme texte, dans l'ordre). Leur hauteur ne se compare pas : un saut de ligne de la
    /// V3 est un paragraphe chez RIG v2. Leur fin non plus : le mode de Word y repartit autrement les blancs d'une ligne (20 points au bout de celles de 3801_CONVOC_DCP 4435272).</summary>
    private static (List<string> Ecarts, int Compares, int Nommes) EcartsHorizontauxHtml(MiseEnPage v2, MiseEnPage v3)
    {
        var (ecarts, compares, nommes) = (new List<string>(), 0, 0);
        var restent = v3.Lignes.Where(l => !double.IsNaN(l.Largeur.Debut)).GroupBy(l => Norme(l.Texte)).ToDictionary(g => g.Key, g => new Queue<Largeur>(g.Select(l => l.Largeur)));
        foreach (var ligne in v2.Lignes.Where(l => !double.IsNaN(l.Largeur.Debut)))
        {
            if (!restent.TryGetValue(Norme(ligne.Texte), out var places) || !places.TryDequeue(out var place)) continue;
            compares++;
            if ((ligne.Largeur with { Fin = place.Fin }).Ecart(place.SansTableauHtml(ligne.Largeur, out var nomme)) is { } decale) ecarts.Add($"« {Court(ligne.Texte)} » {decale}");
            if (nomme) nommes++;
        }
        return (ecarts, compares, nommes);
    }

    /// <summary>« --pages=(dossier) » : rejuge la mise en page des documents qu'un tirage a gardes (« --garder » : CODE-edition-v2.doc et -v3.docx ou -v3.doc), sans base ni nouvelle fusion ; les regles de
    /// la fusion (ZonesRepetees), qui n'en demandent pas non plus, passent d'abord. Rend 1 s'il y a un ecart.</summary>
    private static int PagesGardees(string dossier, string sortie)
    {
        ZonesRepetees();
        using var word = new LecteurWord();
        int egales = 0, autres = 0;
        foreach (var v2 in Directory.GetFiles(dossier, "*-v2.doc").Order(StringComparer.Ordinal))
        {
            var (racine, nom) = (v2[..^"-v2.doc".Length], Path.GetFileName(v2)[..^"-v2.doc".Length]);
            List<string> ecarts;
            var detail = "";
            if (File.Exists(racine + "-v3.docx")) ecarts = EcartsDeMiseEnPage(word, File.ReadAllBytes(v2), File.ReadAllBytes(racine + "-v3.docx"), Path.Combine(sortie, "word"), nom);
            else if (!File.Exists(racine + "-v3.doc") || word.Lire(File.ReadAllBytes(v2), ".doc", null) is not { } a || word.Lire(File.ReadAllBytes(racine + "-v3.doc"), ".doc", null) is not { } b) ecarts = ["document de la V3 absent ou illisible"];
            else
            {
                (ecarts, var compares, var nommes) = EcartsHorizontauxHtml(a, b);
                detail = $" ({compares} paragraphes comparés en largeur, {nommes} décalés de la marge de leur cellule : mode de Word)";
            }
            if (ecarts.Count == 0) egales++;
            else autres++;
            Console.WriteLine($"{(ecarts.Count == 0 ? "égale" : "écart")} {nom}{detail}{(ecarts.Count == 0 ? "" : " : " + string.Join(" ; ", ecarts.Take(4)))}");
        }
        Console.WriteLine($"PAGES : {egales} égales à RIG v2, {autres} avec un écart");
        return autres == 0 && egales > 0 && Echecs.Count == 0 ? 0 : 1;
    }
}

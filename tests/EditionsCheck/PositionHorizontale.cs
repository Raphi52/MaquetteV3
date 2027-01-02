using System.Globalization;
using RigV3.Serveur.Socle.Editions;

// LA POSITION HORIZONTALE DANS LA COMPARAISON DES PAGES (lot 36 du plan-30d57fd7, 02/01/2027). Jusque-la, MiseEnPage (DocumentsWordLot2.cs) ne comparait que page, hauteur et texte : une partie sans
// avocat imprimee 1 cm trop a droite (3801_CONVOC_CX) sortait « identique » deux fois sur trois.
internal static partial class Programme
{
    /// <summary>La place d'un paragraphe sur la largeur de la page, en points depuis le bord gauche : son debut (retrait, alignement) et sa fin (coupe de ses lignes).</summary>
    private readonly record struct Largeur(double Debut, double Fin)
    {
        /// <summary>Un paragraphe sans texte ni image ne se voit pas : sa place ne se compare pas.</summary>
        public static readonly Largeur Invisible = new(double.NaN, double.NaN);

        /// <summary>L'arrondi de Word entre un .doc et un .docx, qui grandit avec la longueur de la ligne : 2,3 points au plus sur les 101 editions du tirage du 02/01/2027 (IM_BORD_INS_ATT 4450598, au bout
        /// d'une ligne de 640 points). Le plus petit vrai decalage mesure : 3,8 points (3801_PRCON_ARRETREMP).</summary>
        private const double Tolerance = 3;

        /// <summary>wdHorizontalPositionRelativeToPage, aux deux bouts de <paramref name="plage"/> (un paragraphe).</summary>
        public static Largeur Lire(dynamic plage)
        {
            dynamic debut = plage.Duplicate, fin = plage.Duplicate;
            debut.Collapse(1);
            fin.MoveEnd(1, -1);
            fin.Collapse(0);
            return new(Position(debut), Position(fin));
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
    }

    /// <summary>Un modele « .html » : la place en largeur des paragraphes du corps que les deux documents ont en commun (le meme texte, dans l'ordre). Leur hauteur ne se compare pas : un saut de ligne de la
    /// V3 est un paragraphe chez RIG v2. Leur fin non plus : le mode de Word y repartit autrement les blancs d'une ligne (20 points au bout de celles de 3801_CONVOC_DCP 4435272).</summary>
    private static (List<string> Ecarts, int Compares) EcartsHorizontauxHtml(MiseEnPage v2, MiseEnPage v3)
    {
        var (ecarts, compares) = (new List<string>(), 0);
        var restent = v3.Lignes.Where(l => !double.IsNaN(l.Largeur.Debut)).GroupBy(l => Norme(l.Texte)).ToDictionary(g => g.Key, g => new Queue<Largeur>(g.Select(l => l.Largeur)));
        foreach (var ligne in v2.Lignes.Where(l => !double.IsNaN(l.Largeur.Debut)))
        {
            if (!restent.TryGetValue(Norme(ligne.Texte), out var places) || !places.TryDequeue(out var place)) continue;
            compares++;
            if ((ligne.Largeur with { Fin = place.Fin }).Ecart(place) is { } decale) ecarts.Add($"« {Court(ligne.Texte)} » {decale}");
        }
        return (ecarts, compares);
    }

    /// <summary>Le tableau d'un modele « .html » recule de la marge de ses cellules, comme dans le .doc de RIG v2 (TableauxWord97).</summary>
    private static void RetraitDesTableaux()
    {
        void Cas(string quoi, string html, string attendu) => Exiger(TableauxWord97.Reculer(html) == attendu, $"tableau d'un modèle .html : {quoi} ({TableauxWord97.Reculer(html)})");
        Cas("la marge de sa cellule (RPT_ETAT_FAILLITE)", "<table style='width:10pt'><tr><td style='padding:0cm 3.5pt 0cm 3.5pt'>", "<table style='margin-left:-3.5pt;width:10pt'><tr><td style='padding:0cm 3.5pt 0cm 3.5pt'>");
        Cas("celle du tableau, son retrait gardé", "<table style='margin-left:5.4pt;mso-padding-alt:0cm 5.4pt 0cm 5.4pt'><tr><td>", "<table style='margin-left:0pt;mso-padding-alt:0cm 5.4pt 0cm 5.4pt'><tr><td>");
        Cas("le tableau contenu recule, pas celui sans marge qui le contient (LOT2_ETAT_END_RSM)", "<table cellpadding=0><tr><td><table border=1 style='mso-padding-alt:0cm 5.4pt 0cm 5.4pt'><tr><td>",
            "<table cellpadding=0><tr><td><table border=1 style='margin-left:-5.4pt;mso-padding-alt:0cm 5.4pt 0cm 5.4pt'><tr><td>");
        Cas("calé à droite sans bord, son texte avance (3801_PRCON_ARRETREMP)", "<table border=0 align=right><tr><td style='padding:0cm 3.5pt 0cm 3.5pt'>x</td></tr></table>", "<table border=0 align=right><tr><td style='padding:0cm 0pt 0cm 7pt'>x</td></tr></table>");
        Cas("calé à droite avec un bord, il ne bouge pas", "<table border=1 align=right><tr><td style='padding:0cm 3.5pt 0cm 3.5pt'>x</td></tr></table>", "<table border=1 align=right><tr><td style='padding:0cm 3.5pt 0cm 3.5pt'>x</td></tr></table>");
    }

    /// <summary>« --pages=(dossier) » : rejuge la mise en page des documents qu'un tirage a gardes (« --garder » : CODE-edition-v2.doc et -v3.docx ou -v3.doc), sans base ni nouvelle fusion ; les regles de
    /// la fusion et des tableaux, qui n'en demandent pas non plus, passent d'abord. Rend 1 s'il y a un ecart.</summary>
    private static int PagesGardees(string dossier, string sortie)
    {
        ZonesRepetees();
        RetraitDesTableaux();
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
                (ecarts, var compares) = EcartsHorizontauxHtml(a, b);
                detail = $" ({compares} paragraphes comparés en largeur)";
            }
            if (ecarts.Count == 0) egales++;
            else autres++;
            Console.WriteLine($"{(ecarts.Count == 0 ? "égale" : "écart")} {nom}{detail}{(ecarts.Count == 0 ? "" : " : " + string.Join(" ; ", ecarts.Take(4)))}");
        }
        Console.WriteLine($"PAGES : {egales} égales à RIG v2, {autres} avec un écart");
        return autres == 0 && egales > 0 && Echecs.Count == 0 ? 0 : 1;
    }
}

using System.IO.Compression;
using System.Text;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE CODE DATAMATRIX (ECC 200) des editions de RIG v2, refait par la V3 (lot 4 du plan-e9308773, 19/12/2026). RIG v2 le dessine par Aspose.BarCode
/// (AmiDLL\AmiAspose\AmiAsposeBarCode.cs:60-88, GetDataMatrix : mode d'encodage automatique, symbole carre de taille automatique, marges de 3 mm,
/// image de 12 x 12 mm a 300 points par pouce, module de 0,5 mm) : le bordereau de numerisation (PlugIn_G_BORDEREAU._CreateImageDataMatrix) porte
/// ainsi « AB|G-9995/T-DEPOT-ACTE/I-1956762 », que le poste de numerisation lit pour ranger la piece scannee.
/// La V3 suit la norme ISO/IEC 16022 : encodage ASCII (deux chiffres par mot de code, un caractere au-dessus de 127 precede du 235), le plus petit
/// symbole carre qui contient les donnees (10 x 10 a 52 x 52), bourrage pseudo-aleatoire (253-state), correction Reed-Solomon sur GF(256)
/// (polynome 301), placement des modules de l'annexe F de la norme, motifs de reperage de chaque region. Le banc tests\EditionsCheck
/// (DocumentsWord.cs) compare la grille ainsi produite, module par module, a l'image que RIG v2 a rangee dans le bordereau de la meme affaire.
/// NON REPRIS : les encodages C40, Text, X12, EDIFACT et Base 256 (le mode automatique d'Aspose peut les choisir quand ils raccourcissent le
/// symbole ; le contenu lu par le scanner est le meme) et les symboles rectangulaires.
/// </summary>
public static class DataMatrix
{
    /// <summary>Taille du symbole, regions de donnees par cote, taille d'une region, mots de donnees, mots de correction, blocs entrelaces.</summary>
    private sealed record Format(int Taille, int Regions, int Region, int Donnees, int Correction, int Blocs);

    private static readonly Format[] Formats =
    [
        new(10, 1, 8, 3, 5, 1), new(12, 1, 10, 5, 7, 1), new(14, 1, 12, 8, 10, 1), new(16, 1, 14, 12, 12, 1),
        new(18, 1, 16, 18, 14, 1), new(20, 1, 18, 22, 18, 1), new(22, 1, 20, 30, 20, 1), new(24, 1, 22, 36, 24, 1),
        new(26, 1, 24, 44, 28, 1), new(32, 2, 14, 62, 36, 1), new(36, 2, 16, 86, 42, 1), new(40, 2, 18, 114, 48, 1),
        new(44, 2, 20, 144, 56, 1), new(48, 2, 22, 174, 68, 1), new(52, 2, 24, 204, 84, 2),
    ];

    /// <summary>La grille du symbole qui porte <paramref name="texte"/> : [ligne, colonne], vrai = module noir. Leve si le texte depasse 52 x 52.</summary>
    public static bool[,] Grille(string texte)
    {
        var donnees = EncoderAscii(texte);
        var f = Formats.FirstOrDefault(x => x.Donnees >= donnees.Count)
                ?? throw new ArgumentException($"Texte trop long pour un DataMatrix carre de 52 x 52 ({donnees.Count} mots de code).", nameof(texte));
        Bourrer(donnees, f.Donnees);
        var mots = Corriger(donnees, f);
        var n = f.Regions * f.Region;
        var placement = Placer(n, n);
        var grille = new bool[f.Taille, f.Taille];
        for (var r = 0; r < n; r++)
            for (var c = 0; c < n; c++)
            {
                var v = placement[r * n + c];
                var noir = v == 1 || (v >= 10 && (mots[v / 10 - 1] & (1 << (8 - v % 10))) != 0);
                grille[r / f.Region * (f.Region + 2) + 1 + r % f.Region, c / f.Region * (f.Region + 2) + 1 + c % f.Region] = noir;
            }
        // Les motifs de reperage de chaque region : colonne de gauche et ligne du bas pleines, ligne du haut et colonne de droite alternees.
        for (var ry = 0; ry < f.Regions; ry++)
            for (var rx = 0; rx < f.Regions; rx++)
            {
                var haut = ry * (f.Region + 2);
                var gauche = rx * (f.Region + 2);
                var bas = haut + f.Region + 1;
                var droite = gauche + f.Region + 1;
                for (var i = 0; i < f.Region + 2; i++)
                {
                    grille[haut + i, gauche] = true;
                    grille[bas, gauche + i] = true;
                    grille[haut, gauche + i] = i % 2 == 0;
                    grille[haut + i, droite] = i % 2 == 1 || haut + i == bas;
                }
            }
        return grille;
    }

    /// <summary>
    /// L'image PNG du symbole, comme AmiAsposeBarCode.GetDataMatrix(texte, true, 300, 12, 12, 0,5, 0,5) de RIG v2 : 12 mm de cote a 300 points par
    /// pouce (142 pixels), le symbole a gauche et en haut apres une marge de 5 pixels, chaque module de <paramref name="module"/> pixels (6 : 0,5 mm).
    /// Mesure le 19/12/2026 sur l'image du bordereau 4448513 de RIG_DEV : 142 x 142 pixels, 22 modules de 6 pixels a partir du pixel 5.
    /// </summary>
    public static byte[] Png(string texte, int cote = 142, int marge = 5, int module = 6)
    {
        var g = Grille(texte);
        var taille = g.GetLength(0);
        var pixels = new bool[cote, cote];
        for (var y = 0; y < taille * module; y++)
            for (var x = 0; x < taille * module; x++)
                if (marge + y < cote && marge + x < cote) pixels[marge + y, marge + x] = g[y / module, x / module];
        return ImagePng(pixels, 300);
    }

    // ------------------------------------------------------------------------------------------------------------- ENCODAGE ET CORRECTION

    private static List<byte> EncoderAscii(string texte)
    {
        var octets = Encoding.Latin1.GetBytes(texte);
        var mots = new List<byte>();
        for (var i = 0; i < octets.Length; i++)
        {
            var c = octets[i];
            if (char.IsAsciiDigit((char)c) && i + 1 < octets.Length && char.IsAsciiDigit((char)octets[i + 1]))
            {
                mots.Add((byte)(130 + (c - '0') * 10 + (octets[i + 1] - '0')));
                i++;
            }
            else if (c < 128) mots.Add((byte)(c + 1));
            else
            {
                mots.Add(235);
                mots.Add((byte)(c - 128 + 1));
            }
        }
        return mots;
    }

    /// <summary>Le bourrage : 129, puis 129 + ((149 × position) mod 253) + 1, ramene sous 255 (position comptee a partir de 1).</summary>
    private static void Bourrer(List<byte> mots, int capacite)
    {
        if (mots.Count < capacite) mots.Add(129);
        while (mots.Count < capacite)
        {
            var position = mots.Count + 1;
            var v = 129 + 149 * position % 253 + 1;
            mots.Add((byte)(v > 254 ? v - 254 : v));
        }
    }

    private static readonly int[] Log = new int[256];
    private static readonly int[] Exp = new int[256];

    static DataMatrix()
    {
        var v = 1;
        for (var i = 0; i < 255; i++)
        {
            Exp[i] = v;
            Log[v] = i;
            v <<= 1;
            if (v >= 256) v ^= 0x12D;
        }
        Exp[255] = Exp[0];
    }

    private static int Mul(int a, int b) => a == 0 || b == 0 ? 0 : Exp[(Log[a] + Log[b]) % 255];

    /// <summary>Les donnees suivies de leur correction ; plusieurs blocs : les mots de donnees et de correction entrelaces, un bloc sur n.</summary>
    private static byte[] Corriger(List<byte> donnees, Format f)
    {
        var parBloc = f.Correction / f.Blocs;
        var resultat = new byte[f.Donnees + f.Correction];
        donnees.CopyTo(resultat);
        // Le polynome generateur (x - a^1)(x - a^2)...(x - a^k).
        var gen = new int[parBloc + 1];
        gen[0] = 1;
        for (var i = 1; i <= parBloc; i++)
        {
            for (var j = i; j >= 1; j--) gen[j] = gen[j - 1] ^ Mul(gen[j], Exp[i]);
            gen[0] = Mul(gen[0], Exp[i]);
        }
        for (var b = 0; b < f.Blocs; b++)
        {
            var bloc = new List<int>();
            for (var i = b; i < f.Donnees; i += f.Blocs) bloc.Add(donnees[i]);
            var reste = new int[parBloc];
            foreach (var d in bloc)
            {
                var k = d ^ reste[parBloc - 1];
                for (var j = parBloc - 1; j > 0; j--) reste[j] = reste[j - 1] ^ Mul(k, gen[j]);
                reste[0] = Mul(k, gen[0]);
            }
            for (var j = 0; j < parBloc; j++) resultat[f.Donnees + b + j * f.Blocs] = (byte)reste[parBloc - 1 - j];
        }
        return resultat;
    }

    // ------------------------------------------------------------------------------------------------------------- PLACEMENT (ISO/IEC 16022, annexe F)

    /// <summary>La matrice de placement : 10 × mot (a partir de 1) + bit (1 = poids fort), 1 = module noir fixe du coin, 0 = blanc.</summary>
    private static int[] Placer(int nrow, int ncol)
    {
        var t = new int[nrow * ncol];
        void Module(int row, int col, int chr, int bit)
        {
            if (row < 0) { row += nrow; col += 4 - (nrow + 4) % 8; }
            if (col < 0) { col += ncol; row += 4 - (ncol + 4) % 8; }
            t[row * ncol + col] = 10 * chr + bit;
        }
        void Utah(int row, int col, int chr)
        {
            Module(row - 2, col - 2, chr, 1); Module(row - 2, col - 1, chr, 2);
            Module(row - 1, col - 2, chr, 3); Module(row - 1, col - 1, chr, 4); Module(row - 1, col, chr, 5);
            Module(row, col - 2, chr, 6); Module(row, col - 1, chr, 7); Module(row, col, chr, 8);
        }
        void Coin1(int chr)
        {
            Module(nrow - 1, 0, chr, 1); Module(nrow - 1, 1, chr, 2); Module(nrow - 1, 2, chr, 3); Module(0, ncol - 2, chr, 4);
            Module(0, ncol - 1, chr, 5); Module(1, ncol - 1, chr, 6); Module(2, ncol - 1, chr, 7); Module(3, ncol - 1, chr, 8);
        }
        void Coin2(int chr)
        {
            Module(nrow - 3, 0, chr, 1); Module(nrow - 2, 0, chr, 2); Module(nrow - 1, 0, chr, 3); Module(0, ncol - 4, chr, 4);
            Module(0, ncol - 3, chr, 5); Module(0, ncol - 2, chr, 6); Module(0, ncol - 1, chr, 7); Module(1, ncol - 1, chr, 8);
        }
        void Coin3(int chr)
        {
            Module(nrow - 3, 0, chr, 1); Module(nrow - 2, 0, chr, 2); Module(nrow - 1, 0, chr, 3); Module(0, ncol - 2, chr, 4);
            Module(0, ncol - 1, chr, 5); Module(1, ncol - 1, chr, 6); Module(2, ncol - 1, chr, 7); Module(3, ncol - 1, chr, 8);
        }
        void Coin4(int chr)
        {
            Module(nrow - 1, 0, chr, 1); Module(nrow - 1, ncol - 1, chr, 2); Module(0, ncol - 3, chr, 3); Module(0, ncol - 2, chr, 4);
            Module(0, ncol - 1, chr, 5); Module(1, ncol - 3, chr, 6); Module(1, ncol - 2, chr, 7); Module(1, ncol - 1, chr, 8);
        }
        int chr = 1, r = 4, c = 0;
        do
        {
            if (r == nrow && c == 0) Coin1(chr++);
            if (r == nrow - 2 && c == 0 && ncol % 4 != 0) Coin2(chr++);
            if (r == nrow - 2 && c == 0 && ncol % 8 == 4) Coin3(chr++);
            if (r == nrow + 4 && c == 2 && ncol % 8 == 0) Coin4(chr++);
            do
            {
                if (r < nrow && c >= 0 && t[r * ncol + c] == 0) Utah(r, c, chr++);
                r -= 2; c += 2;
            } while (r >= 0 && c < ncol);
            r += 1; c += 3;
            do
            {
                if (r >= 0 && c < ncol && t[r * ncol + c] == 0) Utah(r, c, chr++);
                r += 2; c -= 2;
            } while (r < nrow && c >= 0);
            r += 3; c += 1;
        } while (r < nrow || c < ncol);
        if (t[nrow * ncol - 1] == 0) t[nrow * ncol - 1] = t[nrow * ncol - ncol - 2] = 1;
        return t;
    }

    // ------------------------------------------------------------------------------------------------------------- IMAGE PNG

    /// <summary>Une image PNG en niveaux de gris (noir sur blanc), a <paramref name="dpi"/> points par pouce (bloc pHYs).</summary>
    internal static byte[] ImagePng(bool[,] noirs, int dpi)
    {
        var h = noirs.GetLength(0);
        var w = noirs.GetLength(1);
        var brut = new byte[h * (w + 1)];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                brut[y * (w + 1) + 1 + x] = noirs[y, x] ? (byte)0 : (byte)255;
        using var compresse = new MemoryStream();
        using (var z = new ZLibStream(compresse, CompressionLevel.Optimal, leaveOpen: true)) z.Write(brut);
        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var ihdr = new byte[13];
        Grand(ihdr, 0, w);
        Grand(ihdr, 4, h);
        ihdr[8] = 8;
        Bloc(png, "IHDR", ihdr);
        var phys = new byte[9];
        var ppm = (int)Math.Round(dpi / 0.0254);
        Grand(phys, 0, ppm);
        Grand(phys, 4, ppm);
        phys[8] = 1;
        Bloc(png, "pHYs", phys);
        Bloc(png, "IDAT", compresse.ToArray());
        Bloc(png, "IEND", []);
        return png.ToArray();
    }

    private static void Grand(byte[] b, int i, int v)
    {
        b[i] = (byte)(v >> 24); b[i + 1] = (byte)(v >> 16); b[i + 2] = (byte)(v >> 8); b[i + 3] = (byte)v;
    }

    private static void Bloc(Stream s, string type, byte[] donnees)
    {
        var tete = new byte[4];
        Grand(tete, 0, donnees.Length);
        s.Write(tete);
        var t = Encoding.ASCII.GetBytes(type);
        s.Write(t);
        s.Write(donnees);
        var crc = Crc32([.. t, .. donnees]);
        Grand(tete, 0, (int)crc);
        s.Write(tete);
    }

    private static readonly uint[] TableCrc = [.. Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    })];

    private static uint Crc32(byte[] octets)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in octets) c = TableCrc[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}

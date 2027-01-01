using System.Globalization;
using PdfSharp.Drawing;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// Les trois documents qu'une demande d'ordonnance au Tresor joint a chaque PC (PROC_ORDOTPG de RIG v2 2026.6.6) : l'etat des frais, la repartition Chorus et le
/// recapitulatif detaille. Positions et textes fixes releves sur les editions 4451856 a 4451869 de RIG_DEV (lot 25 du plan-30d57fd7, 01/01/2027), en points depuis
/// le haut de la page ; les montants : DllRapportCrystal\RigCrystalFactu\TempTable\OrdonnancesTPG\TableTemporaire{Ordo,ModelOrdotpg}.cs.
/// ECARTS DE FORME, nommes : l'en-tete en Times New Roman (RIG v2 : Garamond, que PDFsharp ne charge pas) ; les maquettes propres a un greffe (Expresso_EtatTresor_NET_3801.rpt
/// et ses quatorze soeurs) ne sont pas portees, la maquette commune sert a tous.
/// </summary>
internal static class DocumentsTresor
{
    /// <summary>L'en-tete commun : la PC, son entreprise, son liquidateur.</summary>
    internal sealed record EnTete(GreffeEditions.PiedExpresso Greffe, string NumPc, string NumRole, string Entreprise, string Siren, string Adresse, string Liquidateur, bool SansEntreprise);

    /// <summary>Une ligne du tableau. <c>NumFacture</c> vide : un encaissement. <c>Premiere</c> : la premiere ligne d'une facture, seule a porter sa date et son numero.</summary>
    internal sealed record Ligne(DateTime? Date, string NumFacture, bool Premiere, string Libelle, decimal Greffe, decimal Huissier, decimal Publicite, decimal Credit);

    internal sealed record Detail(IReadOnlyList<Ligne> Lignes, decimal Solde, IReadOnlyDictionary<decimal, decimal> TvaParTaux, string Greffier, string FonctionGreffier, DateTime Le);

    /// <summary>La repartition Chorus : hors taxe et TVA restant dus par taux, debours restant dus.</summary>
    internal sealed record Chorus(IReadOnlyDictionary<decimal, (decimal Ht, decimal Tva)> Emoluments, decimal Huissier, decimal Publicite);

    /// <summary>Une facture et ses articles, pour les calculs.</summary>
    internal sealed record Piece(string Numero, DateTime Date, decimal Ttc, decimal Tva, IReadOnlyList<Article> Articles);
    internal sealed record Article(string Code, string Type, string Libelle, string Commentaire, int Quantite, decimal PrixHt, decimal Taux, decimal Ttc, decimal Debours, bool? EstHuissier);
    internal sealed record Encaisse(DateTime? Date, string Titre, string Payeur, decimal Montant);

    private static readonly decimal[] Taux = [18.6m, 20.6m, 19.6m, 20m];
    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");
    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string M(decimal m) => DocumentPdf.Montant(m);

    // ---- Les calculs. ----

    /// <summary>Les lignes du tableau (TableTemporaireOrdo.GetAllLines) : chaque article de chaque facture, puis chaque encaissement.</summary>
    internal static List<Ligne> Lignes(IReadOnlyList<Piece> factures, IReadOnlyList<Encaisse> encaissements)
    {
        var lignes = new List<Ligne>();
        foreach (var f in factures)
        {
            // La colonne « Greffe » porte le total de la facture, hors debours, sur sa premiere ligne (ART_HT ; la somme des articles s'en ecarte de quelques centimes) ; les debours restent a leur article.
            var (premiere, greffe) = (true, Math.Round(f.Ttc - f.Articles.Sum(a => a.Debours), 2));
            foreach (var a in f.Articles)
            {
                var prefixe = a.Quantite <= 1 ? a.Code : a.Type == "TI" || a.Code.StartsWith('8') || a.Code.StartsWith('9') ? $"{a.Quantite} " : $"{a.Quantite}x{a.Code}";
                var libelle = string.Join(" - ", prefixe, a.Libelle, a.Commentaire);
                // « ?? false || … » de RIG v2 (TableTemporaireOrdo.cs:98) se lit « l'indicateur de l'article, sinon le code » : le code ne sert qu'a un article inconnu.
                var huissier = a.EstHuissier ?? (a.Code.StartsWith("HUIS", StringComparison.Ordinal) || a.Code == "826");
                lignes.Add(new Ligne(f.Date, f.Numero, premiere, libelle.Length > 258 ? libelle[..258] : libelle, premiere ? greffe : 0, huissier ? a.Debours : 0, huissier ? 0 : a.Debours, 0));
                premiere = false;
            }
        }
        lignes.AddRange(encaissements.Select(e => new Ligne(e.Date, "", true,
            "Encaissement" + (e.Titre.Length > 0 ? " n° " + e.Titre : "") + (e.Payeur.Length > 0 ? " de " + e.Payeur : ""), 0, 0, 0, e.Montant)));
        return lignes;
    }

    /// <summary>La TVA des factures par taux, sans deduire l'encaisse, comme l'ordonnance (InfosMetier.TVAOrdonnance). Le taux d'une facture est le plus fort de ses articles.</summary>
    internal static Dictionary<decimal, decimal> TvaParTaux(IReadOnlyList<Piece> factures)
        => factures.Where(f => f.Articles.Count > 0).GroupBy(TauxDe).ToDictionary(g => g.Key, g => g.Sum(f => f.Tva));

    private static decimal TauxDe(Piece f) => Math.Round(f.Articles.Max(a => a.Taux), 2);

    /// <summary>Ce qui reste du (factures ayant un article, moins l'encaisse).</summary>
    internal static decimal Solde(IReadOnlyList<Piece> factures, IReadOnlyList<Encaisse> encaissements)
        => Math.Round(factures.Where(f => f.Articles.Count > 0).Sum(f => f.Ttc) - encaissements.Sum(e => e.Montant), 2);

    /// <summary>La repartition (TableTemporaireModelOrdotpg.InfosMetier) : l'encaisse couvre d'abord l'huissier, puis la publicite, puis les factures de la plus ancienne a la plus recente ;
    /// un avoir s'ajoute a l'encaisse, hors ses debours.</summary>
    internal static Chorus Repartir(IReadOnlyList<Piece> factures, IReadOnlyList<Encaisse> encaissements, bool lyon)
    {
        decimal encaisse = encaissements.Sum(e => e.Montant), huissier = 0, publicite = 0;
        foreach (var a in factures.SelectMany(f => f.Articles))
        {
            var parLeCode = lyon ? a.Code.StartsWith("H", StringComparison.OrdinalIgnoreCase)
                : a.Code.EndsWith("826", StringComparison.Ordinal) || a.Code.StartsWith("HUIS", StringComparison.OrdinalIgnoreCase);
            if (a.EstHuissier ?? parLeCode) huissier += a.Debours; else publicite += a.Debours;
        }
        void Couvrir(ref decimal du)
        {
            var part = encaisse > du ? du : encaisse;
            (encaisse, du) = (encaisse - part, du - part);
        }
        Couvrir(ref huissier);
        Couvrir(ref publicite);
        var avoirs = factures.Where(f => f.Ttc < 0).ToList();
        encaisse += avoirs.SelectMany(f => f.Articles).Sum(a => a.Debours) - avoirs.Sum(f => f.Ttc);
        var emoluments = new Dictionary<decimal, (decimal Ht, decimal Tva)>();
        foreach (var f in factures.Where(f => f.Ttc > 0 && f.Articles.Count > 0).OrderBy(f => f.Date))
        {
            var taux = TauxDe(f);
            var ht = f.Articles.Sum(a => a.PrixHt * a.Quantite);
            var deja = emoluments.GetValueOrDefault(taux);
            if (encaisse > ht + f.Tva) { encaisse -= ht + f.Tva; emoluments[taux] = deja; continue; }
            var fraction = 1 / (1 + taux / 100);
            emoluments[taux] = (deja.Ht + ht - Math.Round(fraction * encaisse, 2), deja.Tva + f.Tva - Math.Round((1 - fraction) * encaisse, 2));
            encaisse = 0;
        }
        return new Chorus(emoluments.ToDictionary(e => e.Key, e => (Math.Round(e.Value.Ht, 2), Math.Round(e.Value.Tva, 2))), Math.Round(huissier, 2), Math.Round(publicite, 2));
    }

    // ---- Les pages. ----

    private static void Page(DocumentPdf doc, GreffeEditions.PiedExpresso greffe)
    {
        doc.NouvellePage();
        doc.Texte(0, 16.1, "Greffe du Tribunal de Commerce", new XFont("Times New Roman", 14.2, XFontStyleEx.BoldItalic), 594, XStringAlignment.Center);
        doc.Trait(21, 40.4, 574.5, 40.4, 1);
        doc.TraitDuPied(773.4);
        var pied = greffe.Lignes;
        for (var i = 0; i < pied.Count; i++) doc.Texte(100, 780.3 + 10.55 * i, pied[i], DocumentPdf.Police(8), 409, XStringAlignment.Center);
    }

    private static readonly XFontStyleEx TitreSouligne = XFontStyleEx.Bold | XFontStyleEx.Underline;

    private static void Identite(DocumentPdf doc, EnTete e, double y, double xAdresse, double yAdresse, double droitePc, double yPc, double? yRole, double? yLiquidateur)
    {
        XFont normal = DocumentPdf.Police(8.9), petit = DocumentPdf.Police(7.1);
        var titre = $"PROCEDURE COLLECTIVE de {e.Entreprise} ";
        doc.Texte(27, y, titre, normal);
        doc.Texte(27 + doc.Mesurer(titre, normal), y + 1.7, e.Siren, petit);
        doc.Texte(xAdresse, yAdresse, e.Adresse, petit);
        doc.TexteADroite(droitePc, yPc, e.NumPc, DocumentPdf.Police(8.8, true));
        if (yRole is { } r) doc.TexteADroite(droitePc, r, e.NumRole, normal);
        if (yLiquidateur is { } l) doc.Paragraphe(27, l, 540, e.Liquidateur, normal, 10.8);
    }

    private sealed record Forme(string Titre1, string Titre2, double YTitre, double YIdentite, double YTete, double Gauche, double Droite, double[] Colonnes, double[] DroitesMontant, double XLibelle,
        double XDate, double XNumero, string[] Entetes, double[] CentresEntete);

    private static readonly Forme Etat = new("ETAT DES FRAIS AVANCES PAR LE GREFFIER DU GREFFE DU TRIBUNAL DE COMMERCE ET DONT IL", "DEMANDE LE REMBOURSEMENT PAR LE TRESOR PUBLIC", 76.3, 110.6, 188.4, 21, 570.2,
        [61.8, 115.4, 337.2, 394.9, 452.5, 511.5], [393.4, 450.9, 509.4, 568.1], 117.2, 25.7, 70.1, ["Date", "N° facture", "Libellé", "Greffe TTC", "Huissier", "Publicité", "Crédit"],
        [41.3, 88.5, 226, 366, 423.5, 481.9, 540.6]);
    private static readonly Forme Recap = new("RECAPITULATIF DETAILLE DES FRAIS AVANCES PAR LE GREFFIER DU GREFFE DU TRIBUNAL DE", "COMMERCE ET DONT IL DEMANDE LE REMBOURSEMENT PAR LE TRESOR PUBLIC", 61.3, 121.1, 164, 18, 571.5,
        [58.3, 112.1, 336.4, 395.5, 454.1, 513], [393.3, 452.2, 510.8, 569.4], 113.8, 22.5, 66.2, ["Date", "N° facture", "Libellé", "Greffe TTC", "Huissiers", "Publicité", "Crédit"],
        [38, 85.3, 223.8, 365.9, 424.9, 483.4, 541.9]);

    private static readonly XColor Gris = XColor.FromArgb(192, 192, 192), Jaune = XColor.FromArgb(255, 255, 128), Bleu = XColor.FromArgb(0, 0, 255);
    /// <summary>Le bas de la zone des lignes, et la largeur ou Crystal coupe un libelle.</summary>
    private const double Bas = 766, LargeurLibelle = 194.5;

    internal static byte[] EtatDesFrais(EnTete e, Detail d) => Tableau(e, d, Etat, $"État des frais - PC n° {e.NumPc}", "Expresso_EtatTresor");
    internal static byte[] Recapitulatif(EnTete e, Detail d) => Tableau(e, d, Recap, $"Récapitulatif détaillé - PC n° {e.NumPc}", "Expresso_RecapDetailTresor");

    private static byte[] Tableau(EnTete e, Detail d, Forme f, string titre, string sujet)
    {
        using var doc = new DocumentPdf(titre, sujet);
        var etat = ReferenceEquals(f, Etat);
        XFont normal = DocumentPdf.Police(8.9), gras = DocumentPdf.Police(8.8, true), libelleGras = DocumentPdf.Police(7.9, true), libelle = DocumentPdf.Police(8);
        Page(doc, e.Greffe);
        var souligne = new XFont("Times New Roman", 8.8, TitreSouligne);
        doc.Texte(0, f.YTitre, f.Titre1, souligne, 598.8, XStringAlignment.Center);
        doc.Texte(0, f.YTitre + 11.7, f.Titre2, souligne, 596.6, XStringAlignment.Center);
        Identite(doc, e, f.YIdentite, 151.5, f.YIdentite + 14.1, 564, f.YIdentite + (etat ? 1.1 : 0.4), etat ? 123.2 : null, etat ? 147.4 : null);

        var hauteurTete = etat ? 28.0 : 15.1;
        doc.Bande(f.Gauche, f.YTete, f.Droite - f.Gauche, hauteurTete, Gris, 1.5);
        for (var i = 0; i < f.Entetes.Length; i++) doc.Texte(f.CentresEntete[i] - 60, f.YTete + hauteurTete - 12.1, f.Entetes[i], gras, 120, XStringAlignment.Center);
        if (etat)
            foreach (var (code, centre) in new[] { ("10-RZ", 366.0), ("10-RS", 423.5), ("10-RY", 481.9) }) doc.Texte(centre - 40, 190.6, code, libelle, 80, XStringAlignment.Center);

        double haut = f.YTete, y = f.YTete + hauteurTete + 3.2;
        void Montants(decimal[] m, double yMontant, XFont police, XColor? couleur, bool zeros)
        {
            for (var i = 0; i < 4; i++) if (zeros || m[i] != 0) doc.TexteADroite(f.DroitesMontant[i], yMontant, M(m[i]), police, couleur);
        }
        void Colonnes(double bas) { foreach (var x in new[] { f.Gauche, f.Droite }.Concat(f.Colonnes)) doc.Trait(x, haut, x, bas, 1.5); }
        foreach (var l in d.Lignes)
        {
            var police = l.Premiere ? libelleGras : libelle;
            var coupees = doc.Couper(l.Libelle, police, LargeurLibelle);
            var hauteur = 12.4 + 10.55 * (coupees.Count - 1);
            if (y + hauteur > Bas)
            {
                Colonnes(y);
                Page(doc, e.Greffe);
                (haut, y) = (46, 48.3);
            }
            if (l.Premiere)
            {
                if (l.Date is { } date) doc.Texte(f.XDate, y - 0.2, date.ToString("dd/MM/yy", CultureInfo.InvariantCulture), gras);
                doc.Texte(f.XNumero, y - 0.2, l.NumFacture, gras);
            }
            for (var i = 0; i < coupees.Count; i++) doc.Texte(f.XLibelle, y + 0.6 + 10.55 * i, coupees[i], police);
            Montants([l.Greffe, l.Huissier, l.Publicite, l.Credit], y - 0.4, normal, null, zeros: false);
            y += hauteur;
        }
        Colonnes(y);
        if (y + (etat ? 165 : 40) > Bas)
        {
            Page(doc, e.Greffe);
            y = 48.3;
        }
        doc.Bande(f.Gauche, y, f.Droite - f.Gauche, 13, Jaune, 1.5);
        Montants([d.Lignes.Sum(l => l.Greffe), d.Lignes.Sum(l => l.Huissier), d.Lignes.Sum(l => l.Publicite), d.Lignes.Sum(l => l.Credit)], y + 2.4, gras, Bleu, zeros: true);
        doc.Cadre(f.Gauche - 0.5, y + 17.7, f.Droite - f.Gauche + 0.6, 15.7, 1);
        doc.Texte(256.4, y + 20.3, "SOLDE", gras);
        doc.TexteADroite(etat ? 335 : 333.1, y + 20.3, M(d.Solde), gras);
        if (!etat) return doc.Enregistrer();

        y += 34.8;
        foreach (var (taux, tva) in d.TvaParTaux.OrderBy(t => t.Key).Where(t => Taux.Contains(t.Key) && Math.Round(t.Value, 2) != 0))
        {
            doc.TexteADroite(287.4, y, $"dont TVA à {taux.ToString("0.##", Francais)} %", new XFont("Times New Roman", 8.9, XFontStyleEx.Italic));
            doc.TexteADroite(364.4, y, M(tva), normal);
            y += 11.8;
        }
        if (d.TvaParTaux.All(t => !Taux.Contains(t.Key) || Math.Round(t.Value, 2) == 0)) y += 11.8;
        y = doc.Paragraphe(26.2, y + 10, 540, $"Somme en lettres : {EnLettres(d.Solde).ToUpper(Francais)}", normal, 11.8);
        y = doc.Paragraphe(26.2, y + 10.3, 500, $"Je soussigné, {d.Greffier}, {Initiale(d.FonctionGreffier, false)} du Tribunal de Commerce, certifie la sincérité du présent état et en requiers le paiement " +
            "conformément aux dispositions de la loi du 25 janvier 1985, du 26 juillet 2005 et du décret n°2007-812 du 10 mai 2007.", normal, 11.8);
        doc.Texte(26.2, y + 22.3, $"Fait et donné à {e.Greffe.Ville}, le {Jour(d.Le)}.", normal);
        doc.Texte(368.2, y + 30, $"Le {Initiale(d.FonctionGreffier, true)},", normal);
        doc.Texte(368.2, y + 44.7, d.Greffier, normal);
        return doc.Enregistrer();
    }

    private static string Initiale(string texte, bool majuscule)
        => texte.Length == 0 ? texte : (majuscule ? char.ToUpper(texte[0], Francais) : char.ToLower(texte[0], Francais)) + texte[1..];

    internal static byte[] TableauxChorus(EnTete e, Chorus c)
    {
        using var doc = new DocumentPdf($"Répartition CHORUS - PC n° {e.NumPc}", "Expresso_OrdoTPG_Chorus");
        Page(doc, e.Greffe);
        XFont normal = DocumentPdf.Police(8.9), gras = DocumentPdf.Police(8.8, true);
        doc.Texte(0, 51.1, "TABLEAUX CHORUS", new XFont("Times New Roman", 9.8, TitreSouligne), 594, XStringAlignment.Center);
        Identite(doc, e.SansEntreprise ? e with { Entreprise = "PC sans entreprise rattachée" } : e, 97.4, 64.5, 113.1, 545.5, 100.1, 111.6, 132);
        foreach (var (x, y, l, h) in new[] { (82.8, 170.5, 415.2, 215.7), (82.8, 195.3, 415.2, 32.7), (82.8, 259.8, 415.2, 33.4), (82.8, 293.3, 210.4, 29.2), (82.8, 322.8, 415.2, 34.2),
                     (187.8, 170.5, 103.2, 89), (397.8, 170.5, 100.2, 89) }) doc.Cadre(x, y, l, h, 1);
        void Centre(double milieu, double y, string texte, XFont police) => doc.Texte(milieu - 100, y, texte, police, 200, XStringAlignment.Center);
        static string OuTiret(decimal m) => m == 0 ? "-" : M(m);
        double[] milieux = [135.2, 242.9, 344.2, 447.9];
        decimal total = 0;
        for (var i = 0; i < 4; i++)
        {
            var (ht, tva) = c.Emoluments.GetValueOrDefault(Taux[i]);
            var taux = Taux[i].ToString("0.#", Francais);
            total += ht + tva;
            foreach (var (y, texte) in new[] { (172.4, $"Emoluments HT {taux}%"), (184.0, OuTiret(ht)), (198.7, $"TVA {taux}%"), (213.3, OuTiret(tva)), (230.2, $"TOTAL TTC {taux}%"), (244.0, OuTiret(ht + tva)) })
                Centre(milieux[i], y, texte, normal);
        }
        Centre(291.5, 261.7, "TOTAL EMOLUMENTS TTC", normal);
        Centre(291.5, 277, OuTiret(total), normal);
        Centre(187.6, 295.7, "DEBOURS 10 RS Huissier", normal);
        Centre(187.6, 310.5, OuTiret(c.Huissier), normal);
        Centre(396.6, 295.7, "DEBOURS 10 RY Publicité", normal);
        Centre(396.6, 310.5, OuTiret(c.Publicite), normal);
        Centre(291.5, 326.9, "TOTAL DEBOURS", normal);
        Centre(291.5, 343, OuTiret(c.Huissier + c.Publicite), normal);
        Centre(291.5, 359.4, "TOTAL DU", gras);
        Centre(291.5, 374.6, OuTiret(total + c.Huissier + c.Publicite), gras);
        return doc.Enregistrer();
    }

    // ---- Le montant en lettres (AmiString.MontantToLettres et NumberToLetters, AmiString.cs:111-277), ses tournures comprises : « cinquante sept », « vingt un », « deux cent ». ----

    private static readonly string[] Petits = ["", "un", "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix", "onze", "douze", "treize", "quatorze", "quinze", "seize", "dix-sept",
        "dix-huit", "dix-neuf", "vingt"];
    private static readonly string[] Dizaines = ["", "", "vingt", "trente", "quarante", "cinquante", "soixante", "soixante-dix", "quatre-vingt", "quatre-vingt-dix"];

    private static string MoinsDeMille(int n)
    {
        var mots = new List<string>();
        if (n > 99) { if (n > 199) mots.Add(Petits[n / 100]); mots.Add("cent"); n %= 100; }
        if (n is > 70 and < 77) mots.Add(n == 71 ? "soixante et onze" : "soixante-" + Petits[n - 60]);
        else if (n is > 90 and < 97) mots.Add("quatre-vingt-" + Petits[n - 80]);
        else if (n > 20) { mots.Add(Dizaines[n / 10]); if (n % 10 > 0) mots.Add(Petits[n % 10]); }
        else if (n > 0) mots.Add(Petits[n]);
        return string.Join(" ", mots);
    }

    private static string Nombre(int n)
    {
        var mots = new List<string>();
        foreach (var (echelle, nom) in new[] { (1_000_000_000, "milliard"), (1_000_000, "million"), (1000, "mille") })
            if (n >= echelle) { mots.Add(MoinsDeMille(n / echelle) + " " + nom); n %= echelle; }
        if (n > 0) mots.Add(MoinsDeMille(n));
        var texte = string.Join(" ", mots);
        return texte.StartsWith("un mille", StringComparison.Ordinal) ? ("mille " + texte[8..].Trim()).Trim() : texte;
    }

    internal static string EnLettres(decimal montant)
    {
        var absolu = Math.Abs(montant);
        int centimes = (int)(absolu * 100 % 100), euros = (int)Math.Truncate(absolu);
        var morceaux = new List<string>();
        // RIG v2 passe un montant negatif tel quel a NumberToLetters, qui ne le connait pas et n'ecrit alors que « moins euro » : la V3 ecrit le nombre.
        if (euros > 0) morceaux.Add((montant < 0 ? "moins " : "") + Nombre(euros) + (euros > 1 ? " euros" : " euro"));
        if (centimes > 0) morceaux.Add(Nombre(centimes) + (centimes > 1 ? " centimes" : " centime"));
        return string.Join(" et ", morceaux);
    }
}

using System.Globalization;
using PdfSharp.Drawing;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// La lettre de relance d'une facture impayee (PROC_FIMP de RIG v2 2026.6.6, maquettes FIMP_LettreRelance_NET*.rpt), une page : 1er rappel, 2eme
/// rappel, mise en demeure. Textes et positions releves sur des lettres de RIG_DEV tirees au hasard (lot 25 du plan-30d57fd7, 31/12/2026), en points
/// depuis le haut de la page ; les textes fixes sont ceux de la maquette, fautes comprises (« réglement »).
/// </summary>
internal static class LettreRelanceFacture
{
    internal const int ArticlesMax = 7;

    /// <param name="Niveau">Le niveau atteint par cette relance : 1, 2 ou 3 (mise en demeure).</param>
    /// <param name="Destinataire">Le nom puis les lignes d'adresse, une par ligne imprimee.</param>
    /// <param name="Frais">Les factures de frais annoncees et leur montant du ; vide : aucune ligne de frais.</param>
    internal sealed record Contenu(GreffeEditions.PiedExpresso Greffe, DateTime Le, int Niveau, IReadOnlyList<string> Destinataire, string Numero,
        string References, DateTime DateFacture, decimal Ttc, decimal RestantDu, IReadOnlyList<(string Numero, decimal Montant)> Frais,
        IReadOnlyList<string> Articles, string Abrege, string Correspondant)
    {
        internal decimal Total => RestantDu + Frais.Sum(f => f.Montant);
        /// <summary>La date limite de la mise en demeure : dix jours apres la lettre.</summary>
        internal DateTime Limite => Le.Date.AddDays(10);
    }

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    internal static string Titre(int niveau) => niveau switch
    {
        1 => "1er Rappel de paiement",
        2 => "2ème Rappel de paiement",
        _ => "Rappel de paiement - Mise en DEMEURE",
    };

    private static string Euros(decimal m) => DocumentPdf.Montant(m) + " €";
    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    internal static byte[] Pdf(Contenu c)
    {
        using var doc = new DocumentPdf($"Relance de la facture {c.Numero}", "FIMP_LettreRelance");
        doc.NouvellePage();
        XFont normal = DocumentPdf.Police(8.9), gras = DocumentPdf.Police(10.6, true), petitGras = DocumentPdf.Police(7.9, true), pied = DocumentPdf.Police(8);
        var miseEnDemeure = c.Niveau >= 3;

        // Garamond dans RIG v2 : PDFsharp ne sait pas la charger (Facture.cs, meme ecart de forme).
        doc.Texte(0, 17.5, "Greffe du Tribunal de Commerce", new XFont("Times New Roman", 14.2, XFontStyleEx.BoldItalic), 594, XStringAlignment.Center);
        doc.Trait(18, 37.4, 571.5, 37.4, 1);
        doc.Texte(306, 82.8, $"{c.Greffe.Ville}, le {c.Le.ToString("dddd dd MMMM yyyy", Francais)}", normal);
        for (var i = 0; i < c.Destinataire.Count; i++) doc.Texte(306, 144.3 + 11.8 * i, c.Destinataire[i], normal);

        // Le cadre : le rappel et le total a regler.
        doc.Cadre(96.8, 225.2, 418.4, 32.2, 1.5);
        doc.Texte(96.8, 229, Titre(c.Niveau), gras, 418.4, XStringAlignment.Center);
        var avecFrais = c.Frais.Count > 0 ? " (frais de relance compris)" : "";
        var annonce = miseEnDemeure ? $"Montant total à régler{avecFrais} avant le {Jour(c.Limite)} : " : $"Montant total à régler{avecFrais} par retour du courrier : ";
        double largeurAnnonce = doc.Mesurer(annonce, normal), largeurTotal = doc.Mesurer(Euros(c.Total), gras);
        var x = 96.8 + (418.4 - largeurAnnonce - largeurTotal) / 2;
        doc.Texte(x, 246, annonce, normal);
        doc.Texte(x + largeurAnnonce, 244.5, Euros(c.Total), gras);

        doc.Texte(96, 275.8, $"Référence : {c.Numero}{c.References}", DocumentPdf.Police(8.8, true));
        doc.Texte(114, 309.3, "Madame, Monsieur,", normal);
        doc.Texte(96, 332.9, miseEnDemeure
            ? "Sauf erreur ou omission de notre part, et malgré deux lettres de rappel vous restez nous devoir, à ce jour :"
            : "Sauf erreur ou omission de notre part, vous restez nous devoir, à ce jour :", normal);
        doc.Texte(114, 356.5, $"La facture N° {c.Numero} du {Jour(c.DateFacture)}", normal);
        doc.Texte(114, 368.3, $"Montant total de cette facture : {Euros(c.Ttc)}", normal);
        doc.Texte(114, 382.3, "Montant restant dû :", normal);
        doc.Texte(188.8, 380.8, Euros(c.RestantDu), new XFont("Times New Roman", 10.6, XFontStyleEx.Bold | XFontStyleEx.Underline));
        if (c.Frais.Count > 0)
            doc.Texte(114, 394.3, $"Frais de relance (facture n° {string.Join(", ", c.Frais.Select(f => f.Numero))}) : {Euros(c.Frais.Sum(f => f.Montant))}", normal);
        doc.Texte(96, 406.1, "Cette facture a été établie après accomplissement des formalités et concerne :", normal);
        for (var i = 0; i < Math.Min(ArticlesMax, c.Articles.Count); i++) doc.Texte(114, 429.6 + 11.8 * i, c.Articles[i], normal);

        if (miseEnDemeure)
        {
            doc.Texte(114, 524, $"Nous vous mettons en demeure de nous régler cette somme avant le {Jour(c.Limite)}.", normal);
            doc.Texte(114, 535.8, "A défaut nous serons dans l'obligation d'en poursuivre le réglement par toutes voies de droit.", normal);
        }
        else
        {
            doc.Texte(114, 524, "Nous pensons qu'il s'agit d'un oubli de votre part et nous vous prions de bien vouloir vous en acquitter par", normal);
            doc.Texte(96, 535.8, "retour du courrier par tout mode à votre convenance.", normal);
            doc.Texte(114, 559.4, "Si cependant, votre règlement a déjà été effectué, nous vous remercions de nous faire savoir par quel moyen", normal);
            doc.Texte(96, 571.2, "et à quelle date.", normal);
        }
        doc.Texte(114, 606.6, "Veuillez agréer, Madame, Monsieur, nos salutations distinguées.", normal);
        doc.Texte(348, 653.8, "Le Greffier en Chef", normal);

        // Le pied du greffe, et le coupon a renvoyer.
        doc.Trait(12, 762.7, 580, 762.7, 1.5);
        var lignesPied = new[] { c.Greffe.Nom }.Concat(c.Greffe.Adresse).Where(l => l.Length > 0).ToList();
        for (var i = 0; i < lignesPied.Count; i++) doc.Texte(90, 768 + 10.6 * i, lignesPied[i], pied, 326, XStringAlignment.Center);
        doc.Texte(438.5, 763, "Coupon à joindre à votre réglement", petitGras);
        doc.Cadre(422, 773, 159, 57);
        doc.Texte(423.5, 776, $"Objet : Relance Facture {c.Numero}", pied);
        doc.Texte(423.5, 787, $"Client : {c.Abrege}", pied);
        doc.Texte(423.5, 798, $"A payer : {Euros(c.Total)}", pied);
        doc.Texte(423.5, 809, $"Correspondant : {c.Correspondant}", pied);
        return doc.Enregistrer();
    }
}

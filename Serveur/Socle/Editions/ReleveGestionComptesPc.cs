using System.Globalization;
using PdfSharp.Drawing;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// Les deux documents de « Gestion des comptes PC » (PROC_GPCCP de RIG v2 2026.6.6) : le relevé d'un compte, détaillé (maquette GPC_RelCptePC_NET) ou synthétique
/// (GPC_RelCptePCMini_NET), et le détail des comptes cochés (GPC_DetSelPC_NET). Textes et positions relevés sur les documents que RIG v2 a produits dans RIG_DEV en novembre
/// 2026 (éditions 4449801 à 4450595 ; lot 25 du plan-30d57fd7, 01/01/2027), en points depuis le haut de la page. Les données du relevé : ReleveComptePc.LireAsync.
/// Le titre du greffe est en Times New Roman (PDFsharp ne charge pas Garamond, même écart que LettreRelanceFacture).
/// </summary>
internal static class ReleveGestionComptesPc
{
    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    private const double Bas = 774, TexteX = 84, TexteLargeur = 184;

    /// <summary>Les traits verticaux du tableau, et le bord droit des sept montants (HT, TVA, BODACC, INPI, Autres, Débit, Crédit).</summary>
    private static readonly double[] Traits = [14, 46, 83, 286, 339, 378, 407, 440, 467, 495, 534, 572], Droites = [376, 405, 438, 466, 493, 533, 571];

    /// <summary>« Relevé partiel du … au … », « Relevé partiel arrêté au … », « Relevé partiel » ou rien (RequeteReleveGpcCp.TitreEtat).</summary>
    internal static string TitreEtat(bool partiel, DateTime? du, DateTime arrete, DateTime aujourdhui)
    {
        static string Jour(DateTime d) => d.ToString("dd MMMM yyyy", Francais);
        return du is { } debut ? $"Relevé partiel du {Jour(debut)} au {Jour(arrete)}" : arrete.Date < aujourdhui.Date ? $"Relevé partiel arrêté au {Jour(arrete)}" : partiel ? "Relevé partiel" : "";
    }

    /// <summary>Une rangée du tableau. <paramref name="Reference"/> : la référence du client, en maigre après un libellé gras.</summary>
    private sealed record Rangee(string Date, string Facture, string Libelle, string Affectation, decimal?[] Montants, bool Gras, string Reference, bool NouveauBloc, bool Total);

    private static List<Rangee> Rangees(ReleveComptePc.Releve releve, bool synthetique, DateTime arrete)
    {
        var rangees = new List<Rangee>();
        static string Jour(DateTime d) => d.ToString("dd/MM/yy", CultureInfo.InvariantCulture);
        if (releve.Lignes.Count == 0)
            rangees.Add(new Rangee(Jour(arrete), "", "AUCUNE ECRITURE", "", new decimal?[7], false, "", true, false));
        for (var i = 0; i < releve.Lignes.Count;)
        {
            var premiere = releve.Lignes[i];
            if (premiere.Facture.Length == 0)
            {
                rangees.Add(new Rangee(Jour(premiere.Date), "", premiere.Libelle, premiere.Affectation, [null, null, null, null, null, premiere.Debit, premiere.Credit], false, "", true, false));
                i++;
                continue;
            }
            var facture = releve.Lignes.Skip(i).TakeWhile(l => l.Facture == premiere.Facture).ToList();
            i += facture.Count;
            decimal?[] total = [facture.Sum(l => l.Ht), facture.Sum(l => l.Tva), facture.Sum(l => l.Bodacc), facture.Sum(l => l.Inpi), facture.Sum(l => l.Autre), facture.Sum(l => l.Debit), facture.Sum(l => l.Credit)];
            // fix-ok: la maquette de RIG v2 n'imprime la référence qu'à partir de la deuxième facture du relevé (17 demandes relues, 01/01/2027) ; même document que lui.
            var reference = rangees.Exists(r => r.Facture.Length > 0) && premiere.Reference.Length > 0 ? $"({premiere.Reference})" : "";
            if (synthetique || facture.Count == 1)
            {
                rangees.Add(new Rangee(Jour(premiere.Date), premiere.Facture, premiere.Libelle, premiere.Affectation, total, !synthetique, synthetique ? "" : reference, true, false));
                continue;
            }
            for (var n = 0; n < facture.Count; n++)
            {
                var l = facture[n];
                decimal?[] montants = [l.Ht, null, l.Bodacc, l.Inpi, l.Autre, null, null];
                rangees.Add(n == 0 ? new Rangee(Jour(l.Date), l.Facture, l.Libelle, l.Affectation, montants, true, reference, true, false)
                                   : new Rangee("", "", l.Libelle, "", montants, false, "", false, false));
            }
            rangees.Add(new Rangee("", "", $"Total facture : {premiere.Facture}", "", total, true, "", false, true));
        }
        return rangees;
    }

    internal static byte[] Pdf(ReleveComptePc.Releve releve, ReleveComptePc.Demande d, bool synthetique, GreffeEditions.PiedExpresso greffe)
    {
        // « page n/N » demande le nombre de pages : le document se dessine une première fois pour les compter.
        using var compte = Dessiner(releve, d, synthetique, greffe, 0);
        using var final = Dessiner(releve, d, synthetique, greffe, compte.Pages);
        return final.Enregistrer();
    }

    private static DocumentPdf Dessiner(ReleveComptePc.Releve releve, ReleveComptePc.Demande d, bool synthetique, GreffeEditions.PiedExpresso greffe, int pages)
    {
        var doc = new DocumentPdf($"Relevé de compte de PC {releve.Abrege}", synthetique ? "GPC_RelCptePCMini_NET" : "GPC_RelCptePC_NET");
        XFont normal = DocumentPdf.Police(8.9), gras = DocumentPdf.Police(8.8, true), titre = DocumentPdf.Police(9.8, true), petit = DocumentPdf.Police(6.2), petitGras = DocumentPdf.Police(6.2, true);
        decimal debits = releve.Lignes.Sum(l => l.Debit), credits = releve.Lignes.Sum(l => l.Credit), solde = credits - debits;
        var phrase = $"ce compte est {(solde < 0 ? "débiteur" : "créditeur")} de {DocumentPdf.Montant(Math.Abs(solde))} €.";
        var page = 0;

        void Page()
        {
            doc.NouvellePage();
            page++;
            Entete(doc);
            Pied(doc, greffe, page, pages);
            doc.Texte(440, 777.5, "Coupon à joindre à votre réglement", DocumentPdf.Police(7.9, true));
            doc.Trait(440, 788, 581, 788, 0.3);
            doc.Trait(439.5, 788, 439.5, 827, 0.3);
            foreach (var (y, libelle, valeur) in new[] { (790.5, "Objet :", "Relevé de compte PC"), (802.5, "Client :", releve.Abrege), (814.5, "A payer :", $"{DocumentPdf.Montant(solde < 0 ? -solde : 0)} €") })
            {
                doc.Texte(441.5, y, libelle, gras);
                doc.Texte(441.5 + doc.Mesurer(libelle + " ", gras) + 2, y, valeur, normal);
            }
        }

        var destinataire = d.AvecLettre switch { "0" or "" => null, "1" => releve.Client, _ => releve.Payeur };
        if (destinataire is not null)
        {
            Page();
            var arrete = d.Arrete.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            Adresse(doc, 303, 208, destinataire, gras, normal);
            doc.Texte(302.5, 325, $"{greffe.Ville}, le {d.Arrete.ToString("dd MMMM yyyy", Francais)}", normal);
            doc.Texte(71, 376, $"Compte : {releve.Abrege} - {releve.NomClient}", gras);
            doc.Texte(71, 393, "Objet :", gras);
            doc.Texte(100, 393, $"Relevé de compte arrêté au {arrete}", normal);
            doc.Texte(71, 441, $"Nous vous prions de bien vouloir trouver ci-joint {(d.AvecLettre == "1" ? "votre relevé de compte" : $"le relevé du compte {releve.Abrege}")} arrêté au {arrete}.", normal);
            doc.Texte(71, 464, "A cette date, " + phrase, normal);
            if (solde < 0) doc.Texte(71, 488, $"Nous vous remercions d'adresser au greffe la somme de {DocumentPdf.Montant(-solde)} €.", gras);
            doc.Texte(71, 537, "Veuillez agréer l'expression de nos sentiments dévoués.", normal);
            doc.Texte(332, 606, "Le Greffier", normal);
        }

        double y, haut = 0;
        void Tableau()
        {
            Page();
            var intitule = $"Relevé du compte {(releve.GroupePc ? "PC" : "PRV")} {releve.Abrege}";
            doc.Texte(0, 45, intitule, titre, 541, XStringAlignment.Center);
            doc.TexteADroite(568, 47, d.Arrete.ToString("dddd dd MMMM yyyy", Francais), normal);
            doc.Texte(0, 60, d.Titre, normal, 566, XStringAlignment.Center);
            Souligne(doc, 23.5, 84, releve.GroupePc ? "Procédure collective" : "Prévention", normal);
            Adresse(doc, 23.5, 100, releve.Client, gras, normal);
            if (releve.Payeur is not null)
            {
                Souligne(doc, 327.5, 84, d.Partiel ? "Seules les écritures de ce tiers payeur sont visibles :" : "Tiers payeur concerné :", normal);
                Adresse(doc, 327.5, 100, releve.Payeur, gras, normal);
            }
            doc.Bande(14, 176, 558, 17, XColor.FromArgb(192, 192, 192), 1.5);
            string[] colonnes = ["Date", "Facture", "Libellé", "Affectation", "HT", "TVA", "BODACC", "INPI", "Autres", "Débit", "Crédit"];
            for (var i = 0; i < colonnes.Length; i++)
                doc.Texte(Traits[i], 180, colonnes[i], DocumentPdf.Police(colonnes[i] == "BODACC" ? 6.2 : 7.1, true), Traits[i + 1] - Traits[i], XStringAlignment.Center);
            (haut, y) = (176, 195);
        }
        void Fermer(double bas)
        {
            foreach (var x in Traits) doc.Trait(x, haut, x, bas, 1.5);
        }

        y = 0;
        Tableau();
        foreach (var rangee in Rangees(releve, synthetique, d.Arrete))
        {
            var police = rangee.Gras ? petitGras : petit;
            var lignes = doc.Couper(rangee.Libelle, police, TexteLargeur).ToList();
            // La référence suit la dernière ligne du libellé, sinon elle prend la sienne.
            var largeurFin = doc.Mesurer(lignes[^1], police);
            if (rangee.Reference.Length > 0 && largeurFin + 6 + doc.Mesurer(rangee.Reference, petit) > TexteLargeur) { lignes.Add(""); largeurFin = -6; }
            var hauteur = 11.2 + 8.4 * (lignes.Count - 1);
            if (y + hauteur > Bas) { Fermer(Bas); Tableau(); }
            else if (y > 196)
            {
                if (rangee.NouveauBloc) doc.Trait(14, y - 2.4, 572, y - 2.4, synthetique ? 0.25 : 0.5);
                else if (rangee.Total) doc.Trait(83, y - 2.4, 572, y - 2.4, 0.25);
            }
            doc.Texte(19, y, rangee.Date, police);
            doc.Texte(51, y, rangee.Facture, police);
            for (var n = 0; n < lignes.Count; n++) doc.Texte(TexteX, y + 8.4 * n, lignes[n], police);
            if (rangee.Reference.Length > 0) doc.Texte(TexteX + largeurFin + 6, y + 8.4 * (lignes.Count - 1), rangee.Reference, petit);
            doc.Texte(Traits[3], y, rangee.Affectation, police, Traits[4] - Traits[3], XStringAlignment.Center);
            for (var n = 0; n < Droites.Length; n++)
                if (rangee.Montants[n] is { } m && m != 0) doc.TexteADroite(Droites[n], y, DocumentPdf.Montant(m), petit);
            y += hauteur;
        }
        Fermer(y - 2);

        // La bande des totaux, puis le bilan : il passe entier à la page suivante s'il ne tient pas.
        var payeurs = d.Partiel ? [] : releve.Lignes.Where(l => l.Affectation.Length > 0).Select(l => l.Affectation).Distinct().OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
        y -= 2;
        if (y + 82 > Bas) { Page(); y = 42; }
        doc.Bande(14, y, 558, 13, XColor.FromArgb(255, 255, 128), 1.5);
        decimal[] totaux = [releve.Lignes.Sum(l => l.Ht ?? 0), releve.Lignes.Sum(l => l.Tva ?? 0), releve.Lignes.Sum(l => l.Bodacc ?? 0), releve.Lignes.Sum(l => l.Inpi ?? 0), releve.Lignes.Sum(l => l.Autre ?? 0), debits, credits];
        // fix-ok: RIG v2 laisse vide le total « Crédit » d'un compte sans encaissement (4 relevés sur 4, 01/01/2027) ; les autres totaux nuls s'impriment « 0,00 ».
        for (var n = 0; n < totaux.Length; n++) if (n < totaux.Length - 1 || credits != 0) doc.TexteADroite(Droites[n], y + 3, DocumentPdf.Montant(totaux[n]), petitGras, XColors.Blue);
        y += 25;
        foreach (var (libelle, montant, unite, saut) in new[] { ("Total des factures", debits, "TTC", 14.5), ("Total des provisions", credits, "TTC", 16.0), ("Solde", solde, "€", 18.5) })
        {
            doc.Texte(384, y, libelle, libelle == "Solde" ? titre : gras);
            doc.Texte(470, y, ":", gras);
            doc.TexteADroite(537, y, DocumentPdf.Montant(montant), gras);
            doc.Texte(542, y, unite, gras);
            if (libelle == "Total des provisions") doc.Trait(478, y + 13, 571, y + 13, 2);
            y += saut;
        }
        doc.Texte(0, y, "C" + phrase[1..], titre, 592, XStringAlignment.Center);
        y += 30;

        // Ce que chaque tiers payeur doit : seulement sur le relevé complet d'un compte à plusieurs payeurs.
        if (payeurs.Count > 1)
        {
            var colonnes = payeurs.Select(p => (Nom: p, Facture: releve.Lignes.Where(l => l.Affectation == p).Sum(l => l.Debit), Encaisse: releve.Lignes.Where(l => l.Affectation == p).Sum(l => l.Credit)))
                .Append((Nom: "TOTAL", Facture: debits, Encaisse: credits)).ToList();
            XFont moyen = DocumentPdf.Police(8), moyenGras = DocumentPdf.Police(7.9, true);
            foreach (var groupe in colonnes.Chunk(6))
            {
                if (y + 62 > Bas) { Page(); y = 50; }
                double gauche = 101, largeur = 74, droite = gauche + largeur * groupe.Length;
                doc.Cadre(19, y + 20, droite - 19, 42, 0.3);
                doc.Cadre(gauche, y, droite - gauche, 20, 0.3);
                foreach (var (texte, dy) in new[] { ("Facturé", 26.5), ("Encaissé", 36.5), ("SOLDE", 47.0) }) doc.Texte(19, y + dy, texte, moyenGras, 82, XStringAlignment.Center);
                for (var n = 0; n < groupe.Length; n++)
                {
                    var (nom, facture, encaisse) = groupe[n];
                    var x = gauche + largeur * n;
                    doc.Trait(x, y, x, y + 62, 0.3);
                    doc.Texte(x, y + 7, nom, moyenGras, largeur, XStringAlignment.Center);
                    var chiffres = nom == "TOTAL" && n == groupe.Length - 1 ? moyenGras : moyen;
                    doc.TexteADroite(x + 69, y + 26, DocumentPdf.Montant(facture), chiffres);
                    doc.TexteADroite(x + 69, y + 36.5, DocumentPdf.Montant(encaisse), chiffres);
                    doc.TexteADroite(x + 69, y + 46.5, DocumentPdf.Montant(encaisse - facture), gras);
                }
                y += 72;
            }
        }
        return doc;
    }

    /// <summary>Un compte coché de « Imprimer la sélection ». <paramref name="Solde"/> = encaissé - facturé ; <paramref name="Emoluments"/> = facturé - TVA - BODACC - débours.</summary>
    internal sealed record Compte(string Abrege, string NumeroPc, string Nom, string Payeur, decimal Solde, decimal Emoluments, decimal Tva, decimal Bodacc, decimal Debours, decimal Encaisse);

    internal static string TitreDetail(int comptes, DateTime arrete)
        => $"{(comptes == 1 ? "DETAIL DE LA PC SELECTIONNEE" : $"DETAIL DES {comptes.ToString(CultureInfo.InvariantCulture)} PC SELECTIONNEES")} AU {arrete.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";

    internal static byte[] Detail(IReadOnlyList<Compte> comptes, DateTime arrete, GreffeEditions.PiedExpresso greffe)
    {
        using var compte = DessinerDetail(comptes, arrete, greffe, 0);
        using var final = DessinerDetail(comptes, arrete, greffe, compte.Pages);
        return final.Enregistrer();
    }

    private static DocumentPdf DessinerDetail(IReadOnlyList<Compte> comptes, DateTime arrete, GreffeEditions.PiedExpresso greffe, int pages)
    {
        var titre = TitreDetail(comptes.Count, arrete);
        var doc = new DocumentPdf(titre, "GPC_DetSelPC_NET");
        XFont petit = DocumentPdf.Police(6.2), entete = DocumentPdf.Police(7.1, true);
        double[] droites = [364, 405, 440, 476, 515, 567];
        double y = 0;
        var page = 0;
        void Page()
        {
            doc.NouvellePage();
            page++;
            Entete(doc);
            Pied(doc, greffe, page, pages);
            doc.Texte(0, 57, titre, DocumentPdf.Police(8.9), 578, XStringAlignment.Center);
            foreach (var (texte, centre) in new[] { ("Compte", 34.0), ("N° PC", 90.0), ("Nom", 180.0), ("Tiers payeur", 282.0), ("Solde", 345.0), ("Émol. HT", 386.0), ("TVA", 424.0), ("BODACC", 460.0), ("Débours", 497.0), ("Encaissé", 543.0) })
                doc.Texte(centre - 40, 77, texte, entete, 80, XStringAlignment.Center);
            doc.Trait(10, 88, 568, 88, 0.3);
            y = 94;
        }
        void Montants(decimal[] valeurs, double haut)
        {
            for (var n = 0; n < droites.Length; n++) doc.TexteADroite(droites[n], haut, DocumentPdf.Montant(valeurs[n]), petit);
        }
        Page();
        foreach (var c in comptes)
        {
            var nom = doc.Couper(c.Nom, petit, 106);
            var hauteur = 11 + 8.4 * (nom.Count - 1);
            if (y + hauteur > Bas - 8) Page();
            doc.Texte(11, y, c.Abrege, petit);
            doc.Texte(59, y, c.NumeroPc, petit);
            for (var n = 0; n < nom.Count; n++) doc.Texte(122, y + 8.4 * n, nom[n], petit);
            doc.Texte(240, y, c.Payeur, petit);
            Montants([c.Solde, c.Emoluments, c.Tva, c.Bodacc, c.Debours, c.Encaisse], y);
            y += hauteur;
        }
        if (y + 16 > Bas) Page();
        doc.Trait(10, y + 1, 568, y + 1, 0.3);
        doc.Texte(273, y + 4, "Total", entete);
        Montants([comptes.Sum(c => c.Solde), comptes.Sum(c => c.Emoluments), comptes.Sum(c => c.Tva), comptes.Sum(c => c.Bodacc), comptes.Sum(c => c.Debours), comptes.Sum(c => c.Encaisse)], y + 4);
        return doc;
    }

    private static void Entete(DocumentPdf doc)
    {
        doc.Texte(0, 17.5, "Greffe du Tribunal de Commerce", new XFont("Times New Roman", 14.2, XFontStyleEx.BoldItalic), 591, XStringAlignment.Center);
        doc.Trait(18, 38.5, 572, 38.5, 1);
    }

    private static void Pied(DocumentPdf doc, GreffeEditions.PiedExpresso greffe, int page, int pages)
    {
        doc.TraitDuPied(776.5);
        var y = 781.0;
        foreach (var ligne in greffe.Lignes) { doc.Texte(90, y, ligne, DocumentPdf.Police(8), 348, XStringAlignment.Center); y += 10.6; }
        doc.Texte(90, 816, $"page {page.ToString(CultureInfo.InvariantCulture)}/{pages.ToString(CultureInfo.InvariantCulture)}", DocumentPdf.Police(8.9), 360, XStringAlignment.Center);
    }

    private static void Adresse(DocumentPdf doc, double x, double y, ReleveComptePc.Bloc bloc, XFont gras, XFont normal)
    {
        doc.Texte(x, y, bloc.Nom, gras);
        foreach (var ligne in bloc.Lignes.SelectMany(l => l.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))) { y += 11.8; doc.Texte(x, y, ligne, normal); }
    }

    private static void Souligne(DocumentPdf doc, double x, double y, string texte, XFont police)
    {
        doc.Texte(x, y, texte, police);
        doc.Trait(x, y + 9.3, x + doc.Mesurer(texte, police), y + 9.3, 0.4);
    }
}

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// L'EXTRAIT KBIS (KBISXML_1_PDF : 38 905 editions depuis 2025 dans RIG_DEV), fabrique par la V3 depuis sa base. Lot 3 du plan-e9308773 (19/12/2026).
///
/// LE CHEMIN DE RIG v2 (relu dans D:\RigApplication\Source) :
///   1. l'edition KBISXML_1_PDF passe au greffon KBIS du service d'edition (Outils\DLL\RigEditionLot2\Generation\PlugIn_G_KBIS.cs:17-27) : le
///      dossier de l'edition, la signature de PARAMETRE_LIGNE_EDITION (XEX, KBISXML_1_PDF ; « sceau-et-signature » a defaut), puis
///      FichierKBIS.GetFichier(greffe, numero de gestion, signature) (RigTools\FICHIER\FichierKBIS.cs:34) : le service fichier
///      (Outils\Exe\SERVICES\ServiceFichiers\RemoteOperationFichier.cs:729-732) appelle RigKbisXml.CreatePDF ;
///   2. RigKbisXml (Outils\DLL\RigKBIS\KbisXml.cs:82-125) prend le DERNIER Kbis XML du dossier (KBIS_XML, KBIS_IS_LAST = 1 ; le compose par
///      MiseAjourKBisXml s'il n'y en a aucun). Ce XML est la COMPOSITION de RIG v2 (DossierRCS.GetKbisXmlDossier, RigMetier\_Dossier\
///      DossierRCS.cs:2790-2830) ; la V3 la refait depuis SA base : ComposeurExtraitKbis (EcransMain), lu par LectureDossier.CompositionAsync ;
///   3. AjouteDonneesGreffe (KbisXml.cs:184-208) : la date de fraicheur (le jour), Diffusabilite = false (la feuille tait le SIRET et le code
///      NAF), l'adresse du greffe (TableRef\CODE_GREFFE.cs:184-204 : Ligne1, Ligne2, code postal, BureauDistributeur), l'image du sceau.
///      AUCUN code de verification ni QR code : RIG v2 ne pose ni CodeVerification ni URLQRCode (aucune occurrence hors des classes generees
///      du schema), et le DataMatrix d'AmiDatamatrix (Exploit\Exe\AmiDatamatrix) ne sert pas le Kbis ;
///   4. la feuille nationale KbisFromXMLHarmoniseXMLPreformat (le reglage KBISXML_SCHEMA_XSL_HarmoniseToPreformat du greffe) en tire l'en-tete,
///      les rubriques, la signature et le pied : les rubriques sont FeuilleNationaleKbis (EcransMain), l'en-tete et le pied <see cref="EnTeteDe"/> ;
///   5. KbisFromXMLPreformatPDF (XSL-FO) puis Apache FOP 1.1 (FOtoPDFnfop11) : la mise en page, refaite ici avec PDFsharp (<see cref="Pdf"/>) aux
///      mesures relevees sur les PDF de RIG v2 (en points : marges 1 cm et 2 cm, colonne des titres 205, ligne de 14, ligne suivante d'un
///      libelle 9, ligne blanche 7, haut du corps 2,8 cm puis 3,5 cm, bas du corps 806,46).
/// LA REGENERATION : RIG v2 imprime le dernier Kbis XML, recompose par KBisXML2PDF quand un geste pose « Regeneration KBIS » (MessagesBatchV2).
/// La V3 compose le Kbis depuis sa base a chaque impression : il est toujours celui de la base, sans recomposition prealable.
/// ECARTS NOMMES : la police (Times New Roman incorporee ; RIG v2 nomme la Times de base du PDF, memes chasses) ; un libelle long peut se couper
/// a un autre blanc (la feuille joint certains morceaux par un blanc insecable, que FeuilleNationaleKbis rend en blanc simple) ; les mentions
///  ne sont pas justifiees ; les lignes d'une rangee ne se separent pas entre deux pages (FOP peut les separer).
/// Banc : tests\EditionsCheck\Kbis.cs.
/// </summary>
// fix-ok: causes mesurees le 19/12/2026 sur les 14 extraits que RIG_DEV garde avec leur XML (tests\EditionsCheck\Kbis.cs) -- FOP coupe apres un
// trait d'union suivi d'une lettre (« Liquidateur-|judiciaire », Kbis 1338987) ; sans sceau, le bloc de signature est plus court de 54 points et
// tient en bas de page (Kbis 1338855 : une page chez RIG v2, deux quand la V3 gardait la place de l'image).
public static class Kbis
{
    /// <summary>Le code de maquette de RIG v2.</summary>
    public const string Maquette = "KBISXML_1_PDF";

    /// <summary>L'adresse du greffe que RIG v2 pose dans l'extrait avant de l'imprimer (CODE_GREFFE.cs:184-204).</summary>
    public sealed record AdresseGreffe(string Ligne1, string Ligne2, string CodePostal, string Bureau);

    /// <summary>L'en-tete, la signature et le pied de l'extrait (modeles « entete », « signature » et « piedDePage » de la feuille).</summary>
    /// <param name="Greffe">Les lignes du greffe, en gras (la Nouvelle-Caledonie en a deux).</param>
    /// <param name="Adresse">Les lignes d'adresse du greffe ; la derniere, « code postal&#160;bureau », toujours.</param>
    /// <param name="ExtraitKbis">« Extrait Kbis » en tete : le registre du commerce seul.</param>
    /// <param name="Pied">« R.C.S. Grenoble » : le registre et la ville du greffe, au pied de chaque page.</param>
    public sealed record EnTete(string[] Greffe, string[] Adresse, string Gestion, bool ExtraitKbis, string Titre, string Fraicheur, string Pied,
        string Signature);

    // ================================================================================================= L'EN-TETE (feuille 0.35, modele « entete »)

    // Les greffes par tribunal (variables greffes.* de la feuille).
    private static readonly string[] Tj = ["5751", "5752", "5753", "6751", "6752", "6851", "6852"];
    private static readonly string[] Tae = ["1303", "7202", "8701", "6901", "5402", "8401", "8901", "7501", "2202", "7606", "9201", "7803"];
    private static readonly string[] Tmc = ["9742", "9711", "9721", "9731", "9741", "9712", "9761", "9871"];
    private const string NouvelleCaledonie = "9812";

    private static readonly string[] Mois =
        ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"];

    /// <summary>« 27 novembre 2026 » (format-date-long : le jour sans zero, le mois en toutes lettres).</summary>
    public static string DateLongue(DateTime jour)
        => $"{jour.Day.ToString(CultureInfo.InvariantCulture)} {Mois[jour.Month - 1]} {jour.Year.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>accord-greffe : « d'Amiens », « du Mans », « de Grenoble » (la feuille teste la premiere lettre parmi AEIOUY, puis le premier mot).</summary>
    private static string DuGreffe(string ville)
    {
        if (ville.Length == 0 || "AEIOUY".Contains(ville[0], StringComparison.Ordinal)) return "d'" + ville;
        return ville.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() == "le"
            ? "du " + (ville.Length > 3 ? ville[3..] : "") : "de " + ville;
    }

    /// <summary>
    /// Le pied colle-t-il le registre a la ville ? La feuille du greffe (reglage KBISXML_SCHEMA_XSL_HarmoniseToPreformat) en decide : les versions
    /// « xsd 0.32 » a « xsd 0.34 - xsl 1.24 » (dont celle de RIG_DEV, 0.34 FREUID) n'y mettent rien (« R.C.S.Grenoble »), la 0.33 - 1.25 et la
    /// 0.35 un blanc insecable, les plus anciennes un blanc (releve le 19/12/2026 sur \\ged2\Schema_RIG_XSD$\KBisXml).
    /// </summary>
    public static string SeparateurPied(string? feuille)
        => feuille is not null && Regex.IsMatch(feuille, @"xsd 0\.3[234] - xsl 1\.24", RegexOptions.CultureInvariant) ? "" : "\u00A0";

    /// <summary>
    /// L'en-tete de l'extrait de la composition <paramref name="composition"/> (celle de ComposeurExtraitKbis, ou un KBIS_XML de RIG v2) : le
    /// greffe de son identifiant, le registre que dit la lettre du numero, l'immatriculation principale ou secondaire.
    /// </summary>
    /// <param name="numero">Le numero de gestion (« 1994B01022 »).</param>
    /// <param name="jour">La date de fraicheur : le jour de l'impression (AjouteDonneesGreffe).</param>
    /// <param name="separateurPied"><see cref="SeparateurPied"/>.</param>
    public static EnTete EnTeteDe(XElement composition, string numero, AdresseGreffe adresse, DateTime jour, string separateurPied)
    {
        string T(string chemin) => chemin.Split('/').Aggregate((XElement?)composition, (e, nom) => e?.Element(nom))?.Value.Trim() ?? "";
        var lettre = T("Identifiant/NumeroGestion/Statut");
        var registre = lettre is "AC" or "M" or "P" ? "R.S.A.C." : lettre == "I" ? "R.S.E.I.R.L." : "R.C.S.";
        var code = T("Extrait/Personne/Identifiant/Greffe/Code");
        var ville = T("Extrait/Personne/Identifiant/Greffe/Libelle");
        string[] greffe = code == NouvelleCaledonie
            ? ["Direction des Affaires Economiques", "Gouvernement de Nouvelle Calédonie"]
            : [(Tj.Contains(code) ? "Greffe du Tribunal Judiciaire" : Tmc.Contains(code) ? "Greffe du Tribunal Mixte de Commerce"
                : Tae.Contains(code) ? "Greffe du Tribunal des Activités Économiques" : "Greffe du Tribunal de Commerce") + " " + DuGreffe(ville)];
        var titre = registre switch
        {
            "R.S.A.C." => "EXTRAIT D'IMMATRICULATION AU REGISTRE SPECIAL DES AGENTS COMMERCIAUX",
            "R.S.E.I.R.L." => "EXTRAIT D'IMMATRICULATION AU REGISTRE SPECIAL DES ENTREPRENEURS INDIVIDUELS A RESPONSABILITE LIMITEE",
            _ => T("Extrait/Personne/PersonneRCS/ImmatriculationRCS/TypeInscription") == "S"
                ? "EXTRAIT D'IMMATRICULATION SECONDAIRE AU REGISTRE DU COMMERCE ET DES SOCIETES"
                : "EXTRAIT D'IMMATRICULATION PRINCIPALE AU REGISTRE DU COMMERCE ET DES SOCIETES",
        };
        // enteteAdresse : Ligne1, Ligne2 (RIG v2 pose une chaine, vide ou non), Ligne3 (vide), « code postal&#160;bureau ». Une ligne vide ne prend
        // aucune place a l'impression.
        string[] lignes = [.. new[] { adresse.Ligne1, adresse.Ligne2 }.Where(l => l.Length > 0), adresse.CodePostal + "\u00A0" + adresse.Bureau];
        return new EnTete(greffe, lignes, "N° de gestion\u00A0" + numero, registre == "R.C.S.", titre, "à jour au\u00A0" + DateLongue(jour),
            registre + separateurPied + ville, code == NouvelleCaledonie ? "Le registre du commerce de Nouméa" : "Le Greffier");
    }

    // ================================================================================================= LA MISE EN PAGE (KbisFromXMLPreformatPDF)

    private const double PageLargeur = 595.28, PageHauteur = 841.89;
    private const double Gauche = 28.35, Largeur = 510.24, Droite = Gauche + Largeur, ColonneTitre = 205, Retrait = 28.35;
    private const double HautPremiere = 79.37, HautSuivantes = 99.21, BasCorps = 806.46;
    private const double LigneTexte = 9, LigneMin = 10, MargeRangee = 4, Saut = 7, Filet = 13.9;
    // Le titre d'une rubrique : sa ligne de base sous la rangee d'avant, l'interligne de ses lignes, la rangee suivante sous sa derniere ligne
    // (filet ou souligne).
    private const double TitreBase = 17.05, TitreLigne = 9.9, TitreApresFilet = 10.79, TitreApresSouligne = 7.89, BaseRangee = 6.83;

    /// <summary>Les rubriques dont le titre tient sur deux lignes soulignees (cle twoLine="true" de la feuille).</summary>
    private static readonly HashSet<string> TitresSoulignes = new(StringComparer.Ordinal)
    {
        "IDENTIFICATION DU CONJOINT, DE LA PERSONNE LIEE PAR UN PACTE CIVIL DE SOLIDARITE OU VIVANT EN CONCUBINAGE AVEC LE GERANT ASSOCIE UNIQUE OU GERANT ASSOCIE MAJORITAIRE, QUI EXERCE UNE ACTIVITE PROFESSIONNELLE REGULIERE DANS L'ENTREPRISE",
        "IDENTIFICATION DU CONJOINT, DE LA PERSONNE LIEE PAR UN PACTE CIVIL DE SOLIDARITE OU VIVANT EN CONCUBINAGE AVEC LE CHEF D'ENTREPRISE, QUI EXERCE UNE ACTIVITE PROFESSIONNELLE REGULIERE DANS L'ENTREPRISE",
        "MENTIONS DES DECISIONS INTERVENUES DANS DES PROCEDURES DE SAUVEGARDE, DE REDRESSEMENT JUDICIAIRE, DE LIQUIDATION JUDICIAIRE, DE REGLEMENT JUDICIAIRE OU DE LIQUIDATION DES BIENS",
        "MENTIONS RELATIVES AUX SOCIETES AYANT PARTICIPE A UNE OPERATION DE FUSION/SCISSION/APPORT PARTIEL D'ACTIF",
    };

    private static XFont Police(double taille, XFontStyleEx style) => new("Times New Roman", taille, style);

    /// <summary>
    /// Le PDF de l'extrait : en-tete et pied <paramref name="e"/> sur chaque page, les rubriques <paramref name="rubriques"/> (FeuilleNationaleKbis),
    /// la signature, le sceau <paramref name="sceau"/> (une image, ou rien : RIG v2 imprime aussi sans sceau) et « FIN DE L'EXTRAIT » a la fin.
    /// </summary>
    /// <param name="instant">L'heure de l'impression, au pied de chaque page.</param>
    public static byte[] Pdf(EnTete e, IReadOnlyList<RubriqueKbisLue> rubriques, DateTime instant, byte[]? sceau)
    {
        _ = DocumentPdf.Police(10);   // les polices de Windows : DocumentPdf pose le reglage global de PDFsharp
        var roman = Police(10, XFontStyleEx.Regular);
        var italique = Police(10, XFontStyleEx.Italic);
        var gras = Police(10, XFontStyleEx.Bold);
        var grasItalique = Police(10, XFontStyleEx.BoldItalic);
        var titreRubrique = Police(9, XFontStyleEx.Bold);
        var mesure = XGraphics.CreateMeasureContext(new XSize(PageLargeur, PageHauteur), XGraphicsUnit.Point, XPageDirection.Downwards);

        // ---- La mise en page : chaque page est une liste de traces, la derniere recoit la signature.
        var pages = new List<List<Action<XGraphics>>> { new() };
        var y = HautPremiere;
        void Ecrire(string texte, XFont police, double x, double ligne) => pages[^1].Add(g => g.DrawString(texte, police, XBrushes.Black, x, ligne, XStringFormats.BaseLineLeft));
        void Centrer(string texte, XFont police, double ligne)
            => Ecrire(texte, police, Gauche + (Largeur - mesure.MeasureString(texte, police).Width) / 2, ligne);
        void NouvellePage()
        {
            pages.Add([]);
            y = HautSuivantes;
        }

        // Haut de la premiere page : « Extrait Kbis », le titre (centre, coupe aux mots), la date.
        if (e.ExtraitKbis)
        {
            Centrer("Extrait Kbis", Police(11, XFontStyleEx.BoldItalic), y + 8.77);
            y += 12.1;
        }
        y += 15;
        foreach (var ligne in Couper(mesure, e.Titre, gras, Largeur))
        {
            Centrer(ligne, gras, y + 7.86);
            y += 11;
        }
        Centrer(e.Fraicheur, roman, y + 7.86);
        y += 11 + 11;

        foreach (var rubrique in rubriques)
        {
            var lignes = rubrique.Lignes.Where(l => l.Genre is "filet" or "saut" || l.Libelle.Length > 0).ToList();
            if (lignes.All(l => l.Genre == "saut")) continue;
            var souligne = TitresSoulignes.Contains(rubrique.Titre);
            var titre = Couper(mesure, rubrique.Titre, titreRubrique, Largeur);
            var hauteurTitre = TitreBase + TitreLigne * (titre.Count - 1) + (souligne ? TitreApresSouligne : TitreApresFilet);
            var rangees = lignes.Select(l => Rangee(mesure, l, roman, italique, gras, grasItalique)).ToList();
            // Le titre ne reste jamais seul en bas d'une page (keep-with-next) : il part avec la premiere rangee.
            if (y + hauteurTitre + rangees[0].Hauteur > BasCorps) NouvellePage();
            var haut = y;
            for (var i = 0; i < titre.Count; i++)
            {
                var ligne = haut + TitreBase + TitreLigne * i;
                Ecrire(titre[i], titreRubrique, Gauche, ligne);
                var bout = souligne ? Gauche + mesure.MeasureString(titre[i], titreRubrique).Width : Droite;
                if (souligne || i == titre.Count - 1)
                    pages[^1].Add(g => g.DrawLine(new XPen(XColors.Black, 0.9), Gauche, ligne + 2.46, bout, ligne + 2.46));
            }
            y += hauteurTitre;
            foreach (var r in rangees)
            {
                if (y + r.Hauteur > BasCorps) NouvellePage();
                var hautRangee = y;
                foreach (var trace in r.Traces)
                {
                    var t = trace;
                    pages[^1].Add(g => t(g, hautRangee));
                }
                y += r.Hauteur;
            }
        }

        // La signature, le sceau et la fin de l'extrait (pied du tableau, sur la derniere page : keep-together). Sans image (RIG v2 imprime aussi
        // sans sceau : KBisXML2PDF, travail PDF sans signature), la ligne du sceau n'a que la hauteur de son blanc : « FIN DE L'EXTRAIT » 55,95 sous
        // la derniere rangee au lieu de 110,2 (releve sur les Kbis 1338855 et 4450386 de RIG_DEV).
        var finExtrait = sceau is { Length: > 0 } ? 110.2 : 55.95;
        if (y + finExtrait + 2.8 > BasCorps) NouvellePage();
        var bas = y;
        var signature = Police(10, XFontStyleEx.Regular);
        var petit = Police(8.5, XFontStyleEx.Regular);
        Ecrire(e.Signature, signature, Droite - mesure.MeasureString(e.Signature, signature).Width, bas + 18.33);
        // L'image vit jusqu'a l'enregistrement du PDF : PDFsharp la lit en l'ecrivant.
        using var flux = sceau is { Length: > 0 } ? new MemoryStream(sceau) : null;
        using var img = flux is null ? null : XImage.FromStream(flux);
        if (img is not null)
        {
            var largeurSceau = 60.0 * img.PixelWidth / Math.Max(1, img.PixelHeight);
            pages[^1].Add(g => g.DrawImage(img, Droite - 2.13 - largeurSceau, bas + 30.85, largeurSceau, 60));
        }
        const string fin = "FIN DE L'EXTRAIT";
        Ecrire(fin, petit, Droite - mesure.MeasureString(fin, petit).Width, bas + finExtrait);

        // ---- Le dessin : l'en-tete et le pied de chaque page, puis ses traces.
        var enTete10 = Police(10, XFontStyleEx.Bold);
        var adresse8 = Police(8, XFontStyleEx.Regular);
        using var doc = new PdfDocument();
        doc.Info.Title = "Extrait Kbis";
        doc.Info.Creator = "RIG v3";
        for (var n = 0; n < pages.Count; n++)
        {
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(PageLargeur);
            page.Height = XUnit.FromPoint(PageHauteur);
            using var g = XGraphics.FromPdfPage(page);
            var ligne = 19.85;
            for (var i = 0; i < e.Greffe.Length; i++, ligne += 11) g.DrawString(e.Greffe[i], enTete10, XBrushes.Black, Gauche, ligne, XStringFormats.BaseLineLeft);
            ligne += 9.41 - 11;
            foreach (var a in e.Adresse)
            {
                g.DrawString(a, adresse8, XBrushes.Black, Gauche, ligne, XStringFormats.BaseLineLeft);
                ligne += 8.8;
            }
            g.DrawString(e.Gestion, roman, XBrushes.Black, Gauche, ligne - 8.8 + 18.37, XStringFormats.BaseLineLeft);
            var pied = $"{e.Pied} - {instant.ToString("dd/MM/yyyy - HH:mm:ss", CultureInfo.InvariantCulture)} \u00A0";
            g.DrawString(pied, adresse8, XBrushes.Black, Gauche, 817.63, XStringFormats.BaseLineLeft);
            var numero = $"page {(n + 1).ToString(CultureInfo.InvariantCulture)}/{pages.Count.ToString(CultureInfo.InvariantCulture)}";
            g.DrawString(numero, adresse8, XBrushes.Black, Droite - g.MeasureString(numero, adresse8).Width, 817.63, XStringFormats.BaseLineLeft);
            foreach (var trace in pages[n]) trace(g);
        }
        using var sortie = new MemoryStream();
        doc.Save(sortie, false);
        return sortie.ToArray();
    }

    /// <summary>Une rangee du tableau des rubriques : sa hauteur et ses traces, a placer a partir du haut de la rangee.</summary>
    private sealed record RangeeKbis(double Hauteur, List<Action<XGraphics, double>> Traces);

    private static RangeeKbis Rangee(XGraphics mesure, LigneKbisLue l, XFont roman, XFont italique, XFont gras, XFont grasItalique)
    {
        var traces = new List<Action<XGraphics, double>>();
        if (l.Genre == "saut") return new RangeeKbis(Saut, traces);
        if (l.Genre == "filet")
        {
            traces.Add((g, haut) => g.DrawLine(new XPen(XColors.Black, 0.1), Gauche, haut + 7.78, Droite, haut + 7.78));
            return new RangeeKbis(Filet, traces);
        }
        var retrait = l.Retrait && l.Genre != "suite" ? Retrait : 0;
        void Colonne(IReadOnlyList<string> lignes, XFont police, double x)
        {
            for (var i = 0; i < lignes.Count; i++)
            {
                var (texte, decalage) = (lignes[i], BaseRangee + LigneTexte * i);
                traces.Add((g, haut) => g.DrawString(texte, police, XBrushes.Black, x, haut + decalage, XStringFormats.BaseLineLeft));
            }
        }
        int n;
        if (l.Genre == "seul")
        {
            var police = l.Gras ? grasItalique : italique;
            var lignes = Couper(mesure, l.Libelle, police, Largeur - retrait);
            Colonne(lignes, police, Gauche + retrait);
            n = lignes.Count;
        }
        else
        {
            var libelle = Couper(mesure, l.Libelle, l.Gras ? gras : roman, Largeur - ColonneTitre);
            Colonne(libelle, l.Gras ? gras : roman, Gauche + ColonneTitre);
            n = libelle.Count;
            if (l.Genre != "suite" && l.Titre.Length > 0)
            {
                var titre = Couper(mesure, l.Titre, italique, ColonneTitre - retrait);
                Colonne(titre, italique, Gauche + retrait);
                n = Math.Max(n, titre.Count);
            }
        }
        return new RangeeKbis(Math.Max(LigneMin, LigneTexte * n) + MargeRangee, traces);
    }

    /// <summary>
    /// Les lignes d'un texte coupe dans la largeur aux endroits ou FOP coupe (regles de coupure d'Unicode, UAX 14, sans cesure) : a un blanc, et
    /// apres un trait d'union ou un tiret suivi d'une lettre (« Liquidateur-|judiciaire », « Jean-|Marie » : releve sur les Kbis de RIG_DEV).
    /// Un morceau plus long que la largeur deborde.
    /// </summary>
    private static List<string> Couper(XGraphics mesure, string texte, XFont police, double largeur)
    {
        var lignes = new List<string>();
        var courante = "";
        foreach (var mot in texte.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var morceaux = Regex.Split(mot, @"(?<=[\-\u2010\u2013])(?=\p{L})");
            for (var i = 0; i < morceaux.Length; i++)
            {
                var essai = courante.Length == 0 ? morceaux[i] : courante + (i == 0 ? " " : "") + morceaux[i];
                if (courante.Length > 0 && mesure.MeasureString(essai, police).Width > largeur)
                {
                    lignes.Add(courante);
                    courante = morceaux[i];
                }
                else courante = essai;
            }
        }
        if (courante.Length > 0 || lignes.Count == 0) lignes.Add(courante);
        return lignes;
    }

    // ================================================================================================= DEPUIS LA BASE DE LA V3

    /// <summary>L'adresse du greffe <paramref name="codeGreffe"/> (v2.CODE_GREFFE), comme CODE_GREFFE.cs:184-204 l'ecrit.</summary>
    public static async Task<AdresseGreffe> AdresseGreffeAsync(SqlConnection cn, string codeGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT ISNULL(g.R_CODEGREFFE_NUM_VOIE, ''), ISNULL(g.R_CODEGREFFE_COMPLEMENT_NO, ''), COALESCE(t.R_TYPEVOIE_LIBELLE_ECRAN, g.R_CODEGREFFE_TYPE_VOIE, ''),
                   ISNULL(g.R_CODEGREFFE_NOM_VOIE, ''), ISNULL(g.R_CODEGREFFE_BOITE_POSTALE, ''), ISNULL(g.R_CODEGREFFE_SUITE_ADRESSE, ''),
                   ISNULL(g.R_CODEGREFFE_CODE_POSTAL, ''), ISNULL(g.R_CODEGREFFE_LOCALITE_POSTALE, ''), ISNULL(g.R_CODEGREFFE_CEDEX, '')
            FROM v2.CODE_GREFFE AS g LEFT JOIN v2.TYPE_VOIE AS t ON t.R_TYPEVOIE_VALEUR = g.R_CODEGREFFE_TYPE_VOIE
            WHERE g.R_CODEGREFFE_VALEUR = @g
            """, cn);
        cmd.Parameters.AddWithValue("@g", codeGreffe);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return new AdresseGreffe("", "", "", "");
        string C(int i) => r.GetString(i);
        // La valeur d'une colonne DBString de RIG v2 est sans blancs autour.
        string S(int i) => C(i).Trim();
        var ligne1 = $"{S(0)} {S(1)} {S(2)} {S(3)}".Replace("  ", " ", StringComparison.Ordinal).Trim();
        var ligne2 = ((S(4).Length > 0 ? "BP " + S(4) + " " : "") + S(5)).Replace("  ", " ", StringComparison.Ordinal).Trim();
        var bureau = S(7) + (S(8).Length > 0 ? " CEDEX" + (S(8) != "." ? " " + S(8) : "") : "");
        return new AdresseGreffe(ligne1, ligne2, S(6), bureau);
    }

    /// <summary>
    /// Le Kbis du dossier <paramref name="numero"/>, compose depuis la base de la V3 et imprime a l'instant <paramref name="instant"/> ; null si
    /// aucun dossier ne porte ce numero. Le greffe : celui des editions (INFO_GREFFE, comme le service d'edition de RIG v2), sauf
    /// <paramref name="codeGreffe"/>. Le sceau : celui des editions du greffe (ELEMENT_FUSION, reglage KBIS_WEB_SIGNATURE) ; sans
    /// <paramref name="avecSceau"/>, aucun, comme le travail PDF de KBisXML2PDF sans signature.
    /// </summary>
    public static async Task<byte[]?> PdfAsync(SqlConnection cn, string numero, DateTime instant, CancellationToken ct, string? codeGreffe = null,
        bool avecSceau = true)
    {
        codeGreffe ??= await GreffeEditions.CodeGreffeAsync(cn, ct);
        if (await LectureDossier.CompositionAsync(cn, codeGreffe, numero, ct) is not { } composition) return null;
        var enTete = EnTeteDe(composition, CriteresConsultation.Numero(numero), await AdresseGreffeAsync(cn, codeGreffe, ct), instant.Date,
            SeparateurPied(await GreffeEditions.ReglageAsync(cn, "KBISXML_SCHEMA_XSL_HarmoniseToPreformat", ct)));
        var sceau = avecSceau ? (await BordereauNumerisation.SceauAsync(cn, ct))?.Octets : null;
        return Pdf(enTete, FeuilleNationaleKbis.Rubriques(composition, instant.Date), instant, sceau);
    }

    /// <summary>Le Kbis d'une edition KBISXML_1_PDF que RIG v2 n'a pas produite : celui de son dossier (DMNED_VALEUR_ID_SOURCE), a l'heure ; null si
    /// l'edition n'en est pas une.</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int idEdition, CancellationToken ct)
    {
        string? numero;
        await using (var cmd = new SqlCommand("""
            SELECT s.NumeroGestion FROM v2.DEMANDE_EDITION AS de
            LEFT JOIN rec.DossierRcs AS s ON de.DMNED_CODE_ENTITE_SOURCE = 'DOSSIER_RCS' AND s.Id = TRY_CONVERT(int, de.DMNED_VALEUR_ID_SOURCE)
            WHERE de.DMNED_ID_DMNED = @e AND de.DMNED_CODE_MAQUETTE = @m AND de.DMNED_NUM_DOCUMENT_EDITION IS NULL
            """, cn))
        {
            cmd.Parameters.AddWithValue("@e", idEdition);
            cmd.Parameters.AddWithValue("@m", Maquette);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            numero = r.IsDBNull(0) ? null : r.GetString(0).Trim();
        }
        var nom = $"{idEdition.ToString(CultureInfo.InvariantCulture)}_{Maquette}.pdf";
        if (string.IsNullOrEmpty(numero)) return new DocumentEdition(nom, null, null, "Le dossier RCS de ce Kbis est introuvable dans la base du greffe.");
        var pdf = await PdfAsync(cn, numero, DateTime.Now, ct);
        return pdf is null ? new DocumentEdition(nom, null, null, $"Le dossier {numero} est introuvable dans la base du greffe.")
            : new DocumentEdition(nom, "application/pdf", pdf);
    }

    /// <summary>Parmi <paramref name="ids"/>, les editions KBISXML_1_PDF non produites dont le dossier est dans la base : « Visualiser » s'y offre.</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i.ToString(CultureInfo.InvariantCulture)}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT de.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS de
            JOIN rec.DossierRcs AS s ON s.Id = TRY_CONVERT(int, de.DMNED_VALEUR_ID_SOURCE)
            WHERE de.DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND de.DMNED_CODE_MAQUETTE = @m AND de.DMNED_NUM_DOCUMENT_EDITION IS NULL
              AND de.DMNED_CODE_ENTITE_SOURCE = 'DOSSIER_RCS'
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        cmd.Parameters.AddWithValue("@m", Maquette);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }
}

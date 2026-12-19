using System.Globalization;
using System.Text;
using Microsoft.Extensions.Configuration;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using RigV3.Serveur.Socle.AnalyseDepots;

namespace AnalyseDcaSignatureCheck;

// LE BANC DE LA SIGNATURE TRANCHEE SUR LE SERVEUR (lot 15 du plan-d1e0a60a ; DetecteurSignature.cs, MoteurAnalyse.cs).
//
// Il fabrique avec PDFsharp un partage d'essai range comme INTEGRATION_BILANS_DEMAT$ (<greffe>\<id du flux sur 10 chiffres>) :
//   - flux 201 : un proces-verbal SIGNE (une signature manuscrite dessinee sous « Fait à Grenoble, le 30 juin 2025 / Le Président ») et une
//     declaration de confidentialite signee de la meme facon ;
//   - flux 202 : le meme proces-verbal SANS signature ;
//   - flux 203 : un proces-verbal dont la page 2 est BLANCHE (scan vide) : la formule de cloture n'est nulle part ;
//   - flux 204 : la signature est sur la page 1, la formule de cloture sur la page 2 : ce n'est pas la page de cloture -> « je ne sais pas » ;
//   - flux 205 : un bilan seul (page de comptes, tableau chiffre) : aucune signature, aucun proces-verbal.
// Puis il verifie :
//   1. LE DETECTEUR sur trois pages -- signee : une signature au-dessus du seuil d'essai (SeuilEssai), dans le cadre ou elle est dessinee ;
//      bilan et page blanche : rien, ni au seuil calibre ni au seuil d'essai ; le modele livre a la taille et l'empreinte du code ; un modele
//      altere ou absent est refuse avec sa raison (jumeau : le modele livre est accepte).
//   2. LA REGLE DU COTE SUR (SignatureDca.Trancher) : Conforme seulement sur la page de cloture, preuve complete (piece, page, cadre,
//      confiance, phrase voisine) ; sinon la raison d'un « je ne sais pas » -- jamais Non conforme, y compris la page signee au seuil
//      calibre ; les lignes de cloture reconnues et refusees (jumeaux) ; les pages de la nature dans un fichier assemble.
//   3. LES REGLAGES (OptionsSignature.Lire) : section absente ou Active = false -> eteint ; seuil sous le seuil calibre refuse ; seuil egal
//      accepte (jumeau).
//   4. LE MOTEUR (MoteurAnalyse, version dca-1.5.0) : avec le detecteur, presence_signature Conforme sur le flux 201 (seuil d'essai), « Je ne
//      sais pas » avec la seule raison du detecteur sur 202, 203, 204, et sur 201 au seuil calibre ; une lecture IA qui dit « oui » ne rend
//      pas Conforme et n'est pas interrogee quand le detecteur est regle ; sans detecteur, rien ne change (« lecture IA non branchée », et la
//      meme reponse IA « oui » rend Conforme -- jumeau).
//
// Mode calibrage : « AnalyseDcaSignatureCheck.exe --calibrer » (Calibrage.cs), en lecture seule sur RIG_DEV et le partage du greffe 9995.

internal static class Programme
{
    private static readonly List<string> Echecs = [];
    private static int _ok;

    private static void Exiger(bool ok, string quoi)
    {
        if (ok) _ok++;
        else
        {
            Console.WriteLine("ECHEC : " + quoi);
            Echecs.Add(quoi);
        }
    }

    /// <summary>
    /// LE SEUIL D'ESSAI de la voie « Conforme ». Le modele rend rarement plus de 0,90, meme sur une vraie signature (meilleure confiance
    /// mesuree sur les proces-verbaux de RIG_DEV : 0,906) ; la signature dessinee par ce banc obtient 0,85, sous le seuil calibre (0,90) --
    /// au seuil calibre, elle reste « je ne sais pas » (verifie ci-dessous). La regle Conforme est donc jouee avec ce seuil, pose dans le
    /// code (OptionsSignature.Lire le refuserait dans un reglage) ; ses vrais « Conforme » au seuil calibre sont les 3 proces-verbaux du
    /// calibrage (docs/analyse-dca/signature-calibrage.md).
    /// </summary>
    private const double SeuilEssai = 0.80;

    private const string Greffe = "9995";
    private const string Pv = "PJ_236-1-pv_dassemblee_proposition_et_resolution_daffectation_du_resultat_votee.pdf";
    private const string Declaration = "PJ_146-1-declaration_de_confidentialite.pdf";
    private const string Bilan = "PJ_232-1-bilan_et_compte_de_resultat.pdf";

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args is ["--calibrer", ..]) return await Calibrage.LancerAsync(args);
        GlobalFontSettings.UseWindowsFontsUnderWindows = true;

        var racine = Path.Combine(Path.GetTempPath(), "AnalyseDcaSignatureCheck-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Fabriquer(racine);
            var detecteur = new DetecteurSignature(new OptionsSignature());
            var essai = new DetecteurSignature(new OptionsSignature { Seuil = SeuilEssai });
            Detecteur(racine, detecteur);
            ModeleVerifie(racine);
            LignesDeCloture();
            await RegleAsync(racine, detecteur, essai);
            Reglages();
            await MoteurAsync(racine, detecteur, essai);
            Seuil();
        }
        finally
        {
            try { Directory.Delete(racine, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        Console.WriteLine();
        Console.WriteLine(Echecs.Count == 0
            ? $"AnalyseDcaSignatureCheck : tout est vert ({_ok} vérifications)."
            : $"AnalyseDcaSignatureCheck : {Echecs.Count} echec(s) sur {_ok + Echecs.Count} vérifications.");
        return Echecs.Count == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LE PARTAGE D'ESSAI
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Le cadre ou la signature est dessinee sur une page A4 (595 x 842 points) : de 90 a 290 points en largeur, de y a y + 70.</summary>
    private const double SigGauche = 90, SigLargeur = 200, SigHauteur = 70;

    private static readonly string[] TextePv =
    [
        "PROCÈS-VERBAL DE L'ASSEMBLÉE GÉNÉRALE ORDINAIRE DU 30 JUIN 2025",
        "BOULANGERIE DES ESSAIS - SAS au capital de 10 000 euros - RCS GRENOBLE 123 456 789",
        "",
        "Première résolution : l'assemblée générale approuve les comptes de l'exercice clos le 31 décembre 2024.",
        "Deuxième résolution - affectation du résultat : l'assemblée décide d'affecter le bénéfice de 12 500 euros",
        "au compte report à nouveau. Cette résolution est adoptée à l'unanimité.",
        "",
    ];

    private static readonly string[] Cloture = ["Fait à Grenoble, le 30 juin 2025", "Le Président"];

    private static readonly string[] TexteDeclaration =
    [
        "DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS",
        "Annexe 1-5 à l'article A.123-61-1 du code de commerce",
        "Le représentant légal de la société BOULANGERIE DES ESSAIS déclare que les comptes annuels",
        "de l'exercice clos le 31 décembre 2024 ne seront pas rendus publics.",
        "",
    ];

    /// <summary>Une page de PDF : ses lignes, puis (si demande) une signature manuscrite dessinee sous la derniere ligne.</summary>
    private sealed record PageEssai(string[] Lignes, bool Signee = false, bool Bilan = false);

    private static byte[] Pdf(params PageEssai[] pages)
    {
        using var doc = new PdfDocument();
        var fonte = new XFont("Arial", 10);
        foreach (var p in pages)
        {
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(595);
            page.Height = XUnit.FromPoint(842);
            using var gfx = XGraphics.FromPdfPage(page);
            var y = 70d;
            foreach (var l in p.Lignes) { gfx.DrawString(l, fonte, XBrushes.Black, new XPoint(60, y)); y += 16; }
            if (p.Bilan) DessinerBilan(gfx, y);
            if (p.Signee) Signer(gfx, y + 6);
        }
        using var flux = new MemoryStream();
        doc.Save(flux);
        return flux.ToArray();
    }

    /// <summary>Une signature manuscrite : un trait continu qui boucle (une courbe parametree), et un trait de soulignement.</summary>
    private static void Signer(XGraphics gfx, double haut)
    {
        var points = new List<XPoint>();
        for (var i = 0; i <= 400; i++)
        {
            var t = i / 400d * 4 * Math.PI;
            points.Add(new XPoint(SigGauche + t * 10 + 13 * Math.Sin(3 * t), haut + 25 + 16 * Math.Sin(2 * t) * Math.Cos(t / 2)));
        }
        var plume = new XPen(XColors.Black, 1.4) { LineCap = XLineCap.Round, LineJoin = XLineJoin.Round };
        gfx.DrawLines(plume, [.. points]);
        gfx.DrawLine(plume, SigGauche - 4, haut + 47, SigGauche + 136, haut + 40);
    }

    /// <summary>Un tableau de bilan : une grille, des libelles de postes et des montants, comme les formulaires 2050 / 2051.</summary>
    private static void DessinerBilan(XGraphics gfx, double haut)
    {
        var fonte = new XFont("Arial", 8);
        string[] postes = ["Immobilisations incorporelles", "Immobilisations corporelles", "Immobilisations financières", "Stocks et en-cours",
                           "Créances clients", "Autres créances", "Disponibilités", "Charges constatées d'avance", "TOTAL GÉNÉRAL"];
        for (var i = 0; i < postes.Length; i++)
        {
            var y = haut + i * 22;
            gfx.DrawRectangle(XPens.Black, new XRect(50, y, 495, 22));
            gfx.DrawLine(XPens.Black, 300, y, 300, y + 22);
            gfx.DrawLine(XPens.Black, 420, y, 420, y + 22);
            gfx.DrawString(postes[i], fonte, XBrushes.Black, new XPoint(56, y + 14));
            gfx.DrawString((12_345 * (i + 1)).ToString("#,0", CultureInfo.GetCultureInfo("fr-FR")), fonte, XBrushes.Black, new XPoint(330, y + 14));
            gfx.DrawString((9_876 * (i + 2)).ToString("#,0", CultureInfo.GetCultureInfo("fr-FR")), fonte, XBrushes.Black, new XPoint(450, y + 14));
        }
    }

    private static readonly string[] TexteBilan = ["BILAN - ACTIF", "Exercice clos le 31/12/2024 - Désignation de l'entreprise : BOULANGERIE DES ESSAIS", ""];

    private static string Flux(string racine, int id) => Directory.CreateDirectory(Path.Combine(racine, Greffe, id.ToString("D10"))).FullName;

    private static void Fabriquer(string racine)
    {
        var f201 = Flux(racine, 201);
        File.WriteAllBytes(Path.Combine(f201, Pv), Pdf(new PageEssai([.. TextePv, .. Cloture], Signee: true)));
        File.WriteAllBytes(Path.Combine(f201, Declaration), Pdf(new PageEssai([.. TexteDeclaration, .. Cloture], Signee: true)));
        File.WriteAllBytes(Path.Combine(f201, Bilan), Pdf(new PageEssai(TexteBilan, Bilan: true)));
        File.WriteAllBytes(Path.Combine(Flux(racine, 202), Pv), Pdf(new PageEssai([.. TextePv, .. Cloture])));
        File.WriteAllBytes(Path.Combine(Flux(racine, 203), Pv), Pdf(new PageEssai(TextePv), new PageEssai([])));
        File.WriteAllBytes(Path.Combine(Flux(racine, 204), Pv), Pdf(new PageEssai(TextePv, Signee: true), new PageEssai(Cloture)));
        File.WriteAllBytes(Path.Combine(Flux(racine, 205), Bilan), Pdf(new PageEssai(TexteBilan, Bilan: true)));
        // Les trois pages du detecteur, seules : signee (avec sa cloture), bilan, blanche.
        var pages = Directory.CreateDirectory(Path.Combine(racine, "pages")).FullName;
        File.WriteAllBytes(Path.Combine(pages, "signee.pdf"), Pdf(new PageEssai([.. TextePv, .. Cloture], Signee: true)));
        File.WriteAllBytes(Path.Combine(pages, "bilan.pdf"), Pdf(new PageEssai(TexteBilan, Bilan: true)));
        File.WriteAllBytes(Path.Combine(pages, "blanche.pdf"), Pdf(new PageEssai([])));
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 1. LE DETECTEUR
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void Detecteur(string racine, DetecteurSignature detecteur)
    {
        Exiger(detecteur.Indisponible() is null, $"le modèle livré s'ouvre (raison : {detecteur.Indisponible()})");
        var seuil = OptionsSignature.SeuilCalibre;
        PageExaminee Une(string nom) => detecteur.Examiner(File.ReadAllBytes(Path.Combine(racine, "pages", nom)), [1], CancellationToken.None).Single();

        var signee = Une("signee.pdf");
        Console.WriteLine($"  page signée : meilleure confiance {signee.Meilleure:0.000}, {signee.Cadres.FirstOrDefault()?.Cadre}");
        Exiger(signee.Raison is null && signee.Meilleure >= SeuilEssai, $"page signée : une signature au-dessus du seuil d'essai {SeuilEssai} (meilleure {signee.Meilleure:0.000}, raison {signee.Raison})");
        // Le cadre rendu est celui de la signature dessinee : 90-290 pt en largeur (15-49 % de 595), sous la 9e ligne (y 70 + 9 x 16 + 6 = 220 pt, 26 %).
        if (signee.Cadres.FirstOrDefault() is { } c)
        {
            var centreX = (c.Gauche + c.Largeur / 2) * 595;
            var centreY = (c.Haut + c.Hauteur / 2) * 842;
            Exiger(centreX is > SigGauche and < SigGauche + SigLargeur && centreY is > 220 and < 220 + SigHauteur,
                   $"page signée : le cadre est sur la signature dessinée (centre {centreX:0} ; {centreY:0} pt, attendu dans 90-290 ; 220-290)");
        }
        // Bilan et page blanche : rien, ni au seuil calibre ni au seuil d'essai (plus bas).
        var bilan = Une("bilan.pdf");
        Console.WriteLine($"  page de bilan : meilleure confiance {bilan.Meilleure:0.000}");
        Exiger(bilan.Raison is null && bilan.Meilleure < Math.Min(seuil, SeuilEssai), $"page de bilan : rien au-dessus du seuil {Math.Min(seuil, SeuilEssai)} (meilleure {bilan.Meilleure:0.000})");
        var blanche = Une("blanche.pdf");
        Console.WriteLine($"  page blanche : meilleure confiance {blanche.Meilleure:0.000}");
        Exiger(blanche.Raison is null && blanche.Meilleure < Math.Min(seuil, SeuilEssai), $"page blanche : rien au-dessus du seuil {Math.Min(seuil, SeuilEssai)} (meilleure {blanche.Meilleure:0.000})");

        // Une page hors de la piece : non examinee, avec sa raison (jamais d'exception).
        var hors = detecteur.Examiner(File.ReadAllBytes(Path.Combine(racine, "pages", "blanche.pdf")), [3], CancellationToken.None).Single();
        Exiger(hors.Raison?.Contains("page non rendue", StringComparison.Ordinal) == true && hors.Cadres.Count == 0, $"page 3 d'une pièce d'une page : non rendue ({hors.Raison})");
        var corrompu = detecteur.Examiner("%PDF-1.7 tronqué"u8.ToArray(), [1], CancellationToken.None).Single();
        Exiger(corrompu.Raison?.Contains("PDFium n'ouvre pas", StringComparison.Ordinal) == true, $"PDF corrompu : non rendu, avec la raison ({corrompu.Raison})");
    }

    /// <summary>Le modele livre a la taille et l'empreinte ecrites dans le code ; un modele altere (un octet change) ou absent est refuse.</summary>
    private static void ModeleVerifie(string racine)
    {
        var livre = Path.Combine(OptionsSignature.DossierNatif, OptionsSignature.FichierModele);
        Exiger(File.Exists(livre) && new FileInfo(livre).Length == OptionsSignature.TailleModele, $"le modèle livré est à côté du serveur ({livre}, {OptionsSignature.TailleModele} octets)");
        var altere = Path.Combine(racine, "altere.onnx");
        var octets = File.ReadAllBytes(livre);
        octets[octets.Length / 2] ^= 0x5A;
        File.WriteAllBytes(altere, octets);
        var d = new DetecteurSignature(new OptionsSignature { Modele = altere });
        Exiger(d.Indisponible()?.Contains("empreinte SHA-256", StringComparison.Ordinal) == true, $"modèle altéré d'un octet : refusé par son empreinte ({d.Indisponible()})");
        var examinee = d.Examiner(File.ReadAllBytes(Path.Combine(racine, "pages", "signee.pdf")), [1], CancellationToken.None).Single();
        Exiger(examinee.Raison?.StartsWith("détection de signature indisponible", StringComparison.Ordinal) == true && examinee.Cadres.Count == 0,
               $"modèle altéré : la page signée n'est pas examinée ({examinee.Raison})");
        var tronque = Path.Combine(racine, "tronque.onnx");
        File.WriteAllBytes(tronque, octets[..1000]);
        Exiger(new DetecteurSignature(new OptionsSignature { Modele = tronque }).Indisponible()?.Contains("1000 octets", StringComparison.Ordinal) == true,
               "modèle tronqué : refusé par sa taille");
        Exiger(new DetecteurSignature(new OptionsSignature { Modele = Path.Combine(racine, "absent.onnx") }).Indisponible()?.Contains("introuvable", StringComparison.Ordinal) == true,
               "modèle absent : refusé, « introuvable »");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 2. LA REGLE DU COTE SUR
    // ------------------------------------------------------------------------------------------------------------------------------

    private static DossierDca Dossier(int flux) => new()
    {
        Flux = new FluxDca { IdFlux = flux, Siren = "123456789", RaisonSociale = "BOULANGERIE DES ESSAIS", DateCloture = new DateTime(2024, 12, 31),
                             DateCreation = new DateTime(2025, 7, 10) },
        Inpi = new FluxInpi { Lu = true, NiveauConfidentialite = 1 },
        Dossier = new DossierRcsDca { Id = 5001, NumeroGestion = "2015B00001", Siren = "123456789", Denomination = "BOULANGERIE DES ESSAIS",
                                      CodeForme = "AS", Forme = "Société par actions simplifiée", Capital = 10_000m },
        Dirigeants = [new DirigeantDca { Nom = "DUPONT Jean", Fonction = "Président" }],
    };

    private static void LignesDeCloture()
    {
        var d = Dossier(1);
        string? L(string texte) => SignatureDca.LigneDeCloture(texte, d);
        Exiger(L("Approbation des comptes\nFait à Grenoble, le 30 juin 2025") == "Fait à Grenoble, le 30 juin 2025", "« Fait à Grenoble, le 30 juin 2025 » est une clôture");
        Exiger(L("FAIT A PARIS\nLe 12/06/2025") == "FAIT A PARIS", "« FAIT A PARIS » suivi de « Le 12/06/2025 » est une clôture");
        Exiger(L("Fait à Lyon\nen deux exemplaires") is null, "jumeau : « Fait à Lyon » sans date n'est pas une clôture");
        Exiger(L("certifié conforme\npar le PRESIDENT") == "par le PRESIDENT", "« par le PRESIDENT » (copie certifiée) est une clôture");
        Exiger(L("La Gérante") == "La Gérante" && L("Le Président de séance") == "Le Président de séance", "« La Gérante », « Le Président de séance » sont des clôtures");
        Exiger(L("Le Président ouvre la séance à 10 heures.") is null, "jumeau : « Le Président ouvre la séance… » (une phrase du corps) n'est pas une clôture");
        Exiger(L("M. Jean DUPONT, Président") == "M. Jean DUPONT, Président", "le nom du dirigeant inscrit sur une ligne courte est une clôture");
        Exiger(L("Monsieur Jean DUPONT préside la séance et constate le quorum") is null, "jumeau : le nom du dirigeant dans une phrase du corps n'est pas une clôture");
        Exiger(L("M. Paul DUPONT") is null, "jumeau : un autre DUPONT n'est pas le dirigeant inscrit");
    }

    private static async Task<PiecesDuFlux> LireAsync(string racine, int flux)
        => await new LecturePdf(Path.Combine(racine, Greffe), new OptionsPieces { Racine = racine, OrigineRacine = "banc" }).LireAsync(flux, CancellationToken.None);

    private static ControleIa Controle(string id) => QuestionsDca.Controles.Single(c => c.Id == id);

    private static async Task RegleAsync(string racine, DetecteurSignature detecteur, DetecteurSignature essai)
    {
        var f201 = await LireAsync(racine, 201);
        var pv = SignatureDca.Trancher(essai, Controle(QuestionsDca.PresenceSignature), Dossier(201), f201, "", CancellationToken.None);
        Exiger(pv.Conforme, $"flux 201 : le procès-verbal signé est Conforme ({pv.Raison})");
        if (pv.Preuve is { } p)
        {
            Exiger(p.DeTrouve.Piece == Pv && p.DeTrouve.Page == 1 && p.DeTrouve.Phrase == "Fait à Grenoble, le 30 juin 2025",
                   $"preuve : pièce, page 1 et la phrase voisine (la ligne de clôture) — {p.DeTrouve}");
            Exiger(p.DeTrouve.Lecture?.Contains("modèle local", StringComparison.Ordinal) == true && p.DeTrouve.Lecture.Contains("cadre de", StringComparison.Ordinal)
                   && p.Trouve.Contains("confiance", StringComparison.Ordinal), $"preuve : le cadre et la confiance de la signature — {p.Trouve} / {p.DeTrouve.Lecture}");
            Exiger(p.DeTrouve.Complete && p.DAttendu.Champ?.Contains("R.223-24", StringComparison.Ordinal) == true, $"preuve : l'attendu cite la loi du procès-verbal ({p.DAttendu})");
        }
        var dc = SignatureDca.Trancher(essai, Controle(QuestionsDca.SignatureDeclaration), Dossier(201), f201, "", CancellationToken.None);
        Exiger(dc.Conforme && dc.Preuve?.DeTrouve.Piece == Declaration, $"flux 201 : la déclaration de confidentialité signée est Conforme ({dc.Raison})");
        // Au seuil calibre, la signature dessinee (0,85) ne suffit pas : « je ne sais pas », jamais Non conforme -- le cote sur.
        var calibre = SignatureDca.Trancher(detecteur, Controle(QuestionsDca.PresenceSignature), Dossier(201), f201, "", CancellationToken.None);
        Exiger(!calibre.Conforme && calibre.Raison.Contains($"seuil de {OptionsSignature.SeuilCalibre * 100:0} %", StringComparison.Ordinal),
               $"flux 201 au seuil calibré : la signature dessinée reste « je ne sais pas » ({calibre.Raison})");

        var sans = SignatureDca.Trancher(essai, Controle(QuestionsDca.PresenceSignature), Dossier(202), await LireAsync(racine, 202), "", CancellationToken.None);
        Exiger(!sans.Conforme && sans.Raison.Contains("aucune signature au-dessus du seuil", StringComparison.Ordinal) && sans.Raison.Contains("page 1", StringComparison.Ordinal),
               $"flux 202 : procès-verbal non signé = « je ne sais pas » avec la meilleure confiance ({sans.Raison})");
        var blanche = SignatureDca.Trancher(essai, Controle(QuestionsDca.PresenceSignature), Dossier(203), await LireAsync(racine, 203), "", CancellationToken.None);
        Exiger(!blanche.Conforme && blanche.Raison.Contains("aucune page ne porte de formule de clôture", StringComparison.Ordinal)
               && blanche.Raison.Contains("sans texte", StringComparison.Ordinal), $"flux 203 : page de clôture blanche = « je ne sais pas » ({blanche.Raison})");
        var ailleurs = SignatureDca.Trancher(essai, Controle(QuestionsDca.PresenceSignature), Dossier(204), await LireAsync(racine, 204), "", CancellationToken.None);
        Exiger(!ailleurs.Conforme && ailleurs.Raison.Contains("page 2", StringComparison.Ordinal),
               $"flux 204 : signature sur la page 1, clôture sur la page 2 = « je ne sais pas » ({ailleurs.Raison})");
        var aucun = SignatureDca.Trancher(essai, Controle(QuestionsDca.PresenceSignature), Dossier(205), await LireAsync(racine, 205), "", CancellationToken.None);
        Exiger(!aucun.Conforme && aucun.Raison.Contains("aucune pièce du flux n'est reconnue comme le procès-verbal", StringComparison.Ordinal),
               $"flux 205 : pas de procès-verbal = « je ne sais pas » ({aucun.Raison})");
        var nonLues = SignatureDca.Trancher(detecteur, Controle(QuestionsDca.PresenceSignature), Dossier(201), null, "pièces introuvables (banc)", CancellationToken.None);
        Exiger(!nonLues.Conforme && nonLues.Raison == "pièces introuvables (banc)", "pièces non lues : la raison des pièces");

        // Au-dessus de la confiance obtenue, la meme page signee n'est plus Conforme : le seuil est bien celui qui tranche (jumeau).
        var meilleure = essai.Examiner(File.ReadAllBytes(Path.Combine(racine, "pages", "signee.pdf")), [1], CancellationToken.None).Single().Meilleure;
        if (meilleure < 0.99)
        {
            var exigeant = new DetecteurSignature(new OptionsSignature { Seuil = Math.Ceiling(meilleure * 100) / 100 + 0.005 });
            var r = SignatureDca.Trancher(exigeant, Controle(QuestionsDca.PresenceSignature), Dossier(201), f201, "", CancellationToken.None);
            Exiger(!r.Conforme && r.Raison.Contains("aucune signature au-dessus du seuil", StringComparison.Ordinal), $"seuil au-dessus de la confiance : « je ne sais pas » ({r.Raison})");
        }

        // Un fichier assemble : bilan pages 1-2, proces-verbal page 3 -- seules ses pages comptent.
        var assemble = new PieceFlux("1-Bilan Complet.pdf",
            [new PagePiece(1, "BILAN - ACTIF"), new PagePiece(2, "COMPTE DE RÉSULTAT"), new PagePiece(3, "PROCÈS-VERBAL"), new PagePiece(4, "Fait à Lyon, le 1er juin 2025")],
            [new Reperage(NaturePiece.BilanActif, 1, "BILAN - ACTIF"), new Reperage(NaturePiece.CompteResultat, 2, "COMPTE DE RÉSULTAT"),
             new Reperage(NaturePiece.AffectationResultat, 3, "PROCÈS-VERBAL")]);
        Exiger(SignatureDca.PagesDeLaNature(assemble, NaturePiece.AffectationResultat).Select(p => p.Numero).SequenceEqual([3, 4]),
               "fichier assemblé : les pages du procès-verbal sont 3 et 4");
        var pvPuisAnnexe = assemble with
        {
            Reperages = [new Reperage(NaturePiece.AffectationResultat, 1, "PROCÈS-VERBAL"), new Reperage(NaturePiece.Annexe, 3, "ANNEXE")],
        };
        Exiger(SignatureDca.PagesDeLaNature(pvPuisAnnexe, NaturePiece.AffectationResultat).Select(p => p.Numero).SequenceEqual([1, 2]),
               "jumeau : un procès-verbal suivi d'une annexe s'arrête avant l'annexe");
        Exiger(SignatureDca.Tranche(QuestionsDca.PresenceSignature) && SignatureDca.Tranche(QuestionsDca.SignatureDeclaration)
               && !SignatureDca.Tranche(QuestionsDca.SignatureCac) && !SignatureDca.Tranche(QuestionsDca.DateLieuSignature),
               "le détecteur tranche presence_signature et signature_declaration_confidentialite, et eux seuls");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 3. LES REGLAGES
    // ------------------------------------------------------------------------------------------------------------------------------

    private static IConfiguration Config(params (string Cle, string Valeur)[] valeurs)
        => new ConfigurationBuilder().AddInMemoryCollection(valeurs.Select(v => new KeyValuePair<string, string?>(v.Cle, v.Valeur))).Build();

    /// <summary>Le reglage du serveur de dev, trouve en remontant depuis le dossier du banc jusqu'a la racine du depot.</summary>
    private static string? ReglageDuServeurDeDev()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Path.Combine(d.FullName, "Serveur", "appsettings.Development.json") is var f && File.Exists(f)) return f;
        return null;
    }

    private static void Reglages()
    {
        Exiger(OptionsSignature.Lire(Config()) is null, "section AnalyseDepots:Signature absente : détecteur éteint");
        Exiger(OptionsSignature.Lire(Config(("AnalyseDepots:Pieces:PagesMax", "50"))) is null, "jumeau : une autre section d'AnalyseDepots n'allume pas le détecteur");
        Exiger(OptionsSignature.Lire(Config((OptionsSignature.CleActive, "false"))) is null, "Active = false : détecteur éteint");
        var allume = OptionsSignature.Lire(Config((OptionsSignature.CleActive, "true")));
        Exiger(allume is { } a && a.Seuil == OptionsSignature.SeuilCalibre && a.Modele == Path.Combine(OptionsSignature.DossierNatif, OptionsSignature.FichierModele),
               "Active = true : le modèle livré et le seuil calibré");
        var plusHaut = OptionsSignature.SeuilCalibre + (1 - OptionsSignature.SeuilCalibre) / 2;
        Exiger(OptionsSignature.Lire(Config((OptionsSignature.CleSeuil, plusHaut.ToString(CultureInfo.InvariantCulture))))?.Seuil == plusHaut,
               "un seuil plus exigeant que le seuil calibré est accepté");
        Exiger(OptionsSignature.Lire(Config((OptionsSignature.CleSeuil, OptionsSignature.SeuilCalibre.ToString(CultureInfo.InvariantCulture))))?.Seuil == OptionsSignature.SeuilCalibre,
               "jumeau : le seuil calibré lui-même est accepté");
        // Le serveur de dev (Serveur/appsettings.Development.json, celui de donnees-dev.ps1) ALLUME le detecteur, comme la mesure de
        // docs/analyse-dca/fiabilite.md : sans sa section, l'ecran montrerait une analyse sans signature (objection de la relecture finale
        // du plan, 19/12/2026).
        var reglageDev = ReglageDuServeurDeDev();
        Exiger(reglageDev is not null
               && OptionsSignature.Lire(new ConfigurationBuilder().AddJsonFile(reglageDev, optional: false).Build()) is { Seuil: OptionsSignature.SeuilCalibre },
               $"le serveur de dev allume le détecteur au seuil calibré ({reglageDev ?? "Serveur/appsettings.Development.json introuvable"})");
        foreach (var refuse in new[] { (OptionsSignature.SeuilCalibre - 0.01).ToString(CultureInfo.InvariantCulture), "1", "0.5" })
        {
            try
            {
                OptionsSignature.Lire(Config((OptionsSignature.CleSeuil, refuse)));
                Exiger(false, $"seuil {refuse} : refusé au démarrage");
            }
            catch (InvalidOperationException ex) { Exiger(ex.Message.Contains(OptionsSignature.CleSeuil, StringComparison.Ordinal), $"seuil {refuse} : refusé ({ex.Message})"); }
        }
        Exiger(OptionsSignature.Lire(Config((OptionsSignature.CleModele, @"D:\modeles\signature.onnx")))?.Modele == @"D:\modeles\signature.onnx", "Modele : le chemin réglé");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 4. LE MOTEUR
    // ------------------------------------------------------------------------------------------------------------------------------

    private static async Task<ResultatControle> ControleAsync(string racine, int flux, DetecteurSignature? detecteur, string id, ILecteurIa? ia = null)
    {
        var lecteur = new LecturePdf(Path.Combine(racine, Greffe), new OptionsPieces { Racine = racine, OrigineRacine = "banc" });
        var a = await new MoteurAnalyse(lecteur, ia, QuestionsDca.Controles, () => new DateTime(2026, 12, 18, 12, 0, 0), detecteur)
                    .AnalyserAsync(Dossier(flux), CancellationToken.None);
        // dca-1.5.0 au moins (la signature y entre) : chaque lot suivant monte la version (dca-1.6.0 : le proces-verbal lu par le code, lot 16).
        Exiger(Version.TryParse(a.VersionMoteur.Replace("dca-", ""), out var version) && version >= new Version(1, 5, 0), $"version du moteur dca-1.5.0 ou suivante ({a.VersionMoteur})");
        return a.Resultats.Single(r => r.Id == id);
    }

    /// <summary>Une lecture IA simulee qui repond « oui » a la question de signature, citation a l'appui (page 1, la ligne de cloture) : ce
    /// qu'une IA ouverte rendrait sur un proces-verbal qui ECRIT « Fait à …, Le Président » sans etre signe. Elle note les questions recues.</summary>
    private sealed class IaQuiDitOui : ILecteurIa
    {
        public List<string> Questions { get; } = [];

        public Task<ReponseIa> RepondreAsync(QuestionIa question, PieceFlux piece, CancellationToken ct)
        {
            lock (Questions) Questions.Add(question.Id);
            return Task.FromResult(question.Id is QuestionsDca.PresenceSignature or QuestionsDca.SignatureDeclaration
                ? ReponseIa.Trouvee("oui", 1, "Fait à Grenoble, le 30 juin 2025")
                : ReponseIa.JeNeSaisPas("question hors du banc"));
        }
    }

    private static async Task MoteurAsync(string racine, DetecteurSignature detecteur, DetecteurSignature essai)
    {
        var signe = await ControleAsync(racine, 201, essai, QuestionsDca.PresenceSignature);
        Exiger(signe.Verdict == Verdict.Conforme && signe.Preuve?.DeTrouve.Page == 1 && signe.Etage == 2,
               $"moteur, flux 201 : presence_signature Conforme, preuve page 1 ({signe.Verdict} : {signe.Raison})");
        var dc = await ControleAsync(racine, 201, essai, QuestionsDca.SignatureDeclaration);
        Exiger(dc.Verdict == Verdict.Conforme, $"moteur, flux 201 : signature_declaration_confidentialite Conforme ({dc.Verdict} : {dc.Raison})");
        foreach (var (flux, d) in new[] { (202, essai), (203, essai), (204, essai), (201, detecteur) })
        {
            var r = await ControleAsync(racine, flux, d, QuestionsDca.PresenceSignature);
            Exiger(r.Verdict == Verdict.JeNeSaisPas && r.Preuve is null && r.Raison.StartsWith("signature non détectée", StringComparison.Ordinal)
                   && !r.Raison.Contains(MoteurAnalyse.IaNonBranchee, StringComparison.Ordinal),
                   $"moteur, flux {flux} : « Je ne sais pas » avec la seule raison du détecteur, jamais Non conforme ({r.Verdict} : {r.Raison})");
        }
        var eteint = await ControleAsync(racine, 201, null, QuestionsDca.PresenceSignature);
        Exiger(eteint.Verdict == Verdict.JeNeSaisPas && eteint.Raison == MoteurAnalyse.IaNonBranchee,
               $"sans détecteur, rien ne change : « {MoteurAnalyse.IaNonBranchee} » ({eteint.Raison})");

        // « Conforme SEULEMENT si une signature est détectée » : detecteur regle, une lecture IA qui dit « oui » (la formule est ecrite, la page
        // n'est pas signee : flux 202) ne rend PAS Conforme, et elle n'est meme pas interrogee sur la signature.
        var ia = new IaQuiDitOui();
        var iaSeule = await ControleAsync(racine, 202, essai, QuestionsDca.PresenceSignature, ia);
        Exiger(iaSeule.Verdict == Verdict.JeNeSaisPas && iaSeule.Raison.StartsWith("signature non détectée", StringComparison.Ordinal),
               $"détecteur réglé, IA « oui » sur un procès-verbal non signé : « Je ne sais pas », pas Conforme ({iaSeule.Verdict} : {iaSeule.Raison})");
        Exiger(!ia.Questions.Contains(QuestionsDca.PresenceSignature) && !ia.Questions.Contains(QuestionsDca.SignatureDeclaration),
               $"détecteur réglé : la lecture IA n'est pas interrogée sur la signature (questions reçues : {string.Join(", ", ia.Questions)})");
        // Jumeau : detecteur eteint, la meme reponse « oui » rend Conforme comme avant le lot 15 (rien ne change sans le reglage).
        var iaEteint = await ControleAsync(racine, 202, null, QuestionsDca.PresenceSignature, new IaQuiDitOui());
        Exiger(iaEteint.Verdict == Verdict.Conforme, $"jumeau, détecteur éteint : la réponse IA « oui » rend Conforme comme avant ({iaEteint.Verdict} : {iaEteint.Raison})");
        var cac = await ControleAsync(racine, 201, essai, QuestionsDca.SignatureCac);
        Exiger(cac.Verdict != Verdict.Conforme, $"le détecteur ne tranche pas la signature du commissaire aux comptes ({cac.Verdict})");
    }

    /// <summary>Le seuil du code est celui que rend la regle du calibrage (le plus petit centieme au-dessus de la plus haute fausse detection).</summary>
    private static void Seuil()
    {
        Exiger(Calibrage.SeuilSansFausseDetection([0.912, 0.5]) == 0.92 && Calibrage.SeuilSansFausseDetection([0.92]) == 0.93,
               "seuil du calibrage : le centième strictement au-dessus de la plus haute fausse détection");
        Exiger(OptionsSignature.SeuilCalibre is > 0.5 and < 1, $"seuil calibré dans ]0,5 ; 1[ ({OptionsSignature.SeuilCalibre})");
    }
}

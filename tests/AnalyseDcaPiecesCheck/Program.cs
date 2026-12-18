using System.Text;
using Microsoft.Extensions.Configuration;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using RigV3.Serveur.Socle.AnalyseDepots;
using RigV3.Serveur.Socle.Greffes;

// LE BANC DE LA LECTURE DES PIECES D'UN DCA DEMATERIALISE (lot 2 du plan-d1e0a60a ; LecturePdf.cs, ClassementPieces.cs).
//
// Il fabrique, avec PDFsharp, un partage d'essai range comme INTEGRATION_BILANS_DEMAT$ (<greffe>\<id du flux sur 10 chiffres>) :
//   - flux 101 : un PDF texte MULTI-PIECES sans code ni nom declare (bilan actif, passif, compte de resultat, annexe, proces-verbal, tableau
//     des cinq exercices, inventaire, rapport du commissaire), un PJ_232 dont une page est blanche (scan) et une autre ne porte que le tampon
//     DocuSign, un scan PJ_103, une declaration de confidentialite (dont la ligne « Annexe 1-5 a l'article A.123-61-1 » n'est PAS une annexe),
//     un document de synthese qui liste « Compte de resultat », une piece retiree (REMOVED-), un « 1-Bilan Complet.pdf » declare dans
//     v2.DEMAT_DCA, un rapport du commissaire qui joint le bilan, les pieces de publication simplifiee, des formulaires 2050 / 2051 au titre
//     dessine, une annexe seule nommee PJ_232 (« Frais d'etablissement » n'y prouve pas le bilan), un PDF CORROMPU, un PDF TRONQUE, un
//     fichier NON PDF, une piece dans un sous-dossier et un Thumbs.db (qui n'est pas une piece) ;
//   - flux 102 : un dossier qui ne contient qu'un Thumbs.db (vide) ; flux 106 : un dossier vide ; flux 103 : absent ; greffe 0000 : absent ;
//   - flux 104 : un PDF de 5 pages, lu avec une limite de 3 pages puis de 5 (jumeau), et avec une limite de taille juste dessous puis egale.
// Puis : les reglages (appsettings, variable d'environnement du dev, defaut de RIG v2 par le registre), la lecture seule des noms declares,
// la regle de presence de ReglesDca sur un reperage sur ou douteux (jumeaux), et que chaque phrase d'un reperage sur est sur sa page.
//
// Mode outil : « AnalyseDcaPiecesCheck.exe --partage <dossier du greffe> <id du flux> » lit un VRAI flux sur le partage du poste (racine de
// RIG v2 : registre, puis INTEGRATION_BILANS_DEMAT$), en lecture seule, sans base, et affiche ses pieces, pages et reperages.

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

    private const string Greffe = "9995";

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        if (args is ["--partage", var greffe, var id]) return await PartageAsync(greffe, int.Parse(id, System.Globalization.CultureInfo.InvariantCulture));

        var racine = Path.Combine(Path.GetTempPath(), "AnalyseDcaPiecesCheck-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Reglages();
            Fabriquer(racine);
            var options = new OptionsPieces { Racine = racine, OrigineRacine = "banc" };
            var lecteur = new LecturePdf(options.DossierDuGreffe(Greffe), options, (id, _) => Task.FromResult(Declares(id)));
            var flux101 = await LireAsync(lecteur, 101);
            Texte(flux101);
            Illisibles(flux101);
            Classement(flux101);
            await DossiersAsync(racine, options);
            await LimitesAsync(racine);
            LectureSeule();
            Presence(flux101);
        }
        finally
        {
            try { Directory.Delete(racine, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        Console.WriteLine();
        Console.WriteLine(Echecs.Count == 0
            ? $"AnalyseDcaPiecesCheck : tout est vert ({_ok} vérifications)."
            : $"AnalyseDcaPiecesCheck : {Echecs.Count} echec(s) sur {_ok + Echecs.Count} vérifications.");
        return Echecs.Count == 0 ? 0 : 1;
    }

    /// <summary>Les noms que v2.DEMAT_DCA declare pour un flux d'essai (ce que FichiersDeclaresAsync lirait en base).</summary>
    private static IReadOnlyList<FichierDeclare> Declares(int id) => id == 101
        ? [new FichierDeclare("DMTDCA_NOM_FICHIER", "1-Bilan Complet.pdf"), new FichierDeclare("DMTDCA_NOM_FICHIER_BORDEREAU_MANDATAIRE", "2-Document de synthèse.pdf")]
        : [];

    /// <summary>Lit un flux ; une exception est un echec (le contrat : jamais d'exception).</summary>
    private static async Task<PiecesDuFlux> LireAsync(ILecteurPieces lecteur, int id)
    {
        try { return await lecteur.LireAsync(id, CancellationToken.None); }
        catch (Exception ex)
        {
            Exiger(false, $"flux {id} : la lecture lève {ex.GetType().Name} : {ex.Message}");
            return PiecesDuFlux.Introuvable("", "exception");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LE PARTAGE D'ESSAI
    // ------------------------------------------------------------------------------------------------------------------------------

    private static readonly string[] Blanche = [];
    private static readonly string[] Tampon = ["Docusign Envelope ID: 05D36668-63DE-8A14-81B4-4ABE1A2BBAEA"];

    /// <summary>Un PDF ecrit par PDFsharp : une page par tableau de lignes ; un tableau vide = une page sans texte (un cadre dessine, comme un scan).</summary>
    private static byte[] Pdf(params string[][] pages)
    {
        using var doc = new PdfDocument();
        var fonte = new XFont("Arial", 10);
        foreach (var lignes in pages)
        {
            var page = doc.AddPage();
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawRectangle(XPens.Gray, new XRect(30, 30, page.Width.Point - 60, page.Height.Point - 60));
            var y = 60d;
            foreach (var l in lignes) { gfx.DrawString(l, fonte, XBrushes.Black, new XPoint(50, y)); y += 16; }
        }
        using var flux = new MemoryStream();
        doc.Save(flux);
        return flux.ToArray();
    }

    private static string Flux(string racine, int id, string greffe = Greffe) => Directory.CreateDirectory(Path.Combine(racine, greffe, id.ToString("D10"))).FullName;

    private static void Fabriquer(string racine)
    {
        var d = Flux(racine, 101);
        File.WriteAllBytes(Path.Combine(d, "PieceJointe1.pdf"), Pdf(
            ["BOULANGERIE DES ESSAIS", "1 BILAN - ACTIF", "ACTIF IMMOBILISÉ", "Immobilisations incorporelles 1 200", "TOTAL GÉNÉRAL 45 300"],
            ["2 BILAN - PASSIF avant répartition", "Capital social ou individuel 10 000", "Capitaux propres 25 000", "TOTAL GÉNÉRAL 45 300"],
            ["3 COMPTE DE RÉSULTAT DE L'EXERCICE (En liste)", "Chiffre d'affaires net 120 000", "RÉSULTAT DE L'EXERCICE 8 500"],
            ["Annexe aux comptes annuels", "Le compte de résultat, présenté sous forme de liste, affiche un total de produits de 121 000 euros."],
            ["PROCÈS-VERBAL DES DÉCISIONS DE L'ASSOCIÉ UNIQUE DU 30 JUIN 2026", "DEUXIÈME RÉSOLUTION", "L'associé unique décide d'affecter le bénéfice de 8 500 euros en réserves."],
            ["RÉSULTATS DE LA SOCIÉTÉ AU COURS DES CINQ DERNIERS EXERCICES", "Capital en fin d'exercice 10 000"],
            ["LISTE D'INVENTAIRE AU 31/12/2025", "Stock de farine 1 200"],
            ["Rapport du commissaire aux comptes sur les comptes annuels", "Exercice clos le 31 décembre 2025"]));
        File.WriteAllBytes(Path.Combine(d, "PJ_232-1001-bilan_compte_de_resultat_et_annexes.pdf"), Pdf(
            ["N° 2050 20261 BILAN - ACTIF", "Immobilisations incorporelles 1 200", "TOTAL GÉNÉRAL 45 300"],
            ["BILAN - PASSIF avant répartition", "Capitaux propres 25 000"],
            ["DGFiP N° 2052 - SD 20263 (En liste) COMPTE DE RÉSULTAT DE L'EXERCICE", "Chiffre d'affaires net 120 000"],
            Blanche,
            ["ANNEXE", "Règles et méthodes comptables", "Le compte de résultat, présenté sous forme de liste, affiche un total de 121 000 euros."],
            Tampon));
        File.WriteAllBytes(Path.Combine(d, "PJ_103-1004-compte_de_resultat.pdf"), Pdf(Blanche, Tampon));
        File.WriteAllBytes(Path.Combine(d, "PJ_236-1002-pv_dassemblee_proposition_et_resolution_daffectation_du_resultat_votee.pdf"), Pdf(
            ["BOULANGERIE DES ESSAIS", "EXTRAIT DU PROCÈS-VERBAL DES DÉCISIONS A CARACTÈRE ORDINAIRE", "DE L'ASSOCIÉ UNIQUE EN DATE DU 30 JUIN 2026",
             "AFFECTATION DU RÉSULTAT CLOS AU 31 DÉCEMBRE 2025"]));
        File.WriteAllBytes(Path.Combine(d, "PJ_146-1003-declaration_de_confidentialite.pdf"), Pdf(
            ["DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS - MICRO-ENTREPRISE", "Annexe 1-5 à l'article A. 123-61-1 du Code de commerce",
             "Déclare que les comptes annuels ne seront pas rendus publics.", "Compte de résultat"]));
        File.WriteAllBytes(Path.Combine(d, "PJ_99-1005-Document_de_Synthese_K0001_v1.pdf"), Pdf(
            ["GUICHET UNIQUE DES ENTREPRISES", "Synthèse de dépôt – Dépôt de comptes annuels", "Pièces jointes déposées", "Compte de résultat", "Bilan actif"]));
        File.WriteAllBytes(Path.Combine(d, "REMOVED-PJ_102-1006-bilan_actif_passif.pdf"), Pdf(["Bilan Actif", "Immobilisations 1 000"], ["Bilan Passif", "Capitaux propres 900"]));
        File.WriteAllBytes(Path.Combine(d, "1-Bilan Complet.pdf"), Pdf(
            ["Bilan Actif", "Immobilisations incorporelles 1 200"], Blanche, ["DÉCISIONS DE L'ASSOCIÉ UNIQUE", "Affectation du résultat de l'exercice"]));
        File.WriteAllBytes(Path.Combine(d, "PJ_235-1010-rapport_cac.pdf"), Pdf(
            ["Rapport du commissaire aux comptes sur les comptes annuels", "Opinion"], ["BILAN - ACTIF", "Immobilisations 1 000"]));
        File.WriteAllBytes(Path.Combine(d, "PJ_128-1008-tableau_resultats_des_5_derniers_exercices.pdf"), Pdf(
            ["Tableau des résultats des cinq derniers exercices", "2021 2022 2023 2024 2025"]));
        File.WriteAllBytes(Path.Combine(d, "PJ_105-1009-depot_de_linventaire.pdf"), Pdf(["INVENTAIRE AU 31/12/2025", "Stock 1 200"]));
        File.WriteAllBytes(Path.Combine(d, "PJ_154-1011-bilan_de_publication_simplifiee.pdf"), Pdf(["Bilan actif (présentation simplifiée)", "Total 45 300"]));
        File.WriteAllBytes(Path.Combine(d, "PJ_151-1012-compte_de_resultat_de_publication_simplifiee.pdf"), Pdf(["Compte de résultat de publication simplifiée", "Total 120 000"]));
        // Les formulaires 2050 / 2051 dont le titre est dessine, pas ecrit (PJ_233 de la copie de dev) : les indices confirment le nom...
        File.WriteAllBytes(Path.Combine(d, "PJ_233-1013-bilan_et_annexes.pdf"), Pdf(
            ["Capital souscrit non appelé", "Frais d'établissement *", "Autres immobilisations incorporelles 1 200", "Disponibilités 3 400", "TOTAL GÉNÉRAL 45 300"],
            ["avant répartition", "Capital social ou individuel (1)* 10 000", "Réserve légale (3) 1 000", "Emprunts et dettes auprès des établissements de crédit 5 000"]));
        // ... mais une annexe seule, dont le tableau des amortissements porte « Frais d'etablissement », ne prouve pas le bilan (PJ_232-401908961).
        File.WriteAllBytes(Path.Combine(d, "PJ_232-1014-bilan_compte_de_resultat_et_annexes.pdf"), Pdf(
            ["Tableau des amortissements", "Frais d'établissement 1 000", "Autres immobilisations incorporelles 2 000", "Capital social ou individuel", "Réserve légale"]));
        var corrompu = new byte[3000];
        new Random(42).NextBytes(corrompu);
        File.WriteAllBytes(Path.Combine(d, "corrompu.pdf"), [.. Encoding.ASCII.GetBytes("%PDF-1.7\n"), .. corrompu]);
        var valide = Pdf(["Bilan Actif"], ["Bilan Passif"]);
        File.WriteAllBytes(Path.Combine(d, "tronque.pdf"), valide[..(valide.Length / 3)]);
        File.WriteAllText(Path.Combine(d, "bordereau.xml"), "<?xml version=\"1.0\"?><bordereau/>");
        File.WriteAllBytes(Path.Combine(d, "Thumbs.db"), [0, 1, 2]);
        var sous = Directory.CreateDirectory(Path.Combine(d, "regularisation")).FullName;
        File.WriteAllBytes(Path.Combine(sous, "PJ_104-1007-annexe_aux_comptes_annuels.pdf"), Pdf(["ANNEXE", "Règles et méthodes comptables"]));

        File.WriteAllBytes(Path.Combine(Flux(racine, 102), "Thumbs.db"), [0, 1, 2]);
        Flux(racine, 106);
        File.WriteAllBytes(Path.Combine(Flux(racine, 104), "long.pdf"), Pdf(["ANNEXE page 1"], ["ANNEXE page 2"], ["ANNEXE page 3"], ["ANNEXE page 4"], ["ANNEXE page 5"]));
    }

    private static PieceFlux? Piece(PiecesDuFlux f, string nom) => f.Pieces.FirstOrDefault(p => p.Fichier == nom);

    // ------------------------------------------------------------------------------------------------------------------------------
    // TEXTE, PAGES SANS TEXTE, PIECES ILLISIBLES
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void Texte(PiecesDuFlux f)
    {
        Console.WriteLine("=== texte page par page");
        Exiger(f.Introuvables is null, $"flux 101 : lu ({f.Introuvables})");
        Exiger(f.Emplacement.EndsWith(Path.Combine(Greffe, "0000000101"), StringComparison.Ordinal), $"flux 101 : emplacement <greffe>\\<id sur 10 chiffres> ({f.Emplacement})");
        var noms = f.Pieces.Select(p => p.Fichier).ToList();
        Exiger(noms.Count == 19, $"flux 101 : les 19 pièces (tous les fichiers, sous-dossier compris, sans Thumbs.db) : {string.Join(" | ", noms)}");
        Exiger(!noms.Contains("Thumbs.db"), "Thumbs.db n'est pas une pièce");
        Exiger(noms.Contains(Path.Combine("regularisation", "PJ_104-1007-annexe_aux_comptes_annuels.pdf")), "la pièce du sous-dossier est lue, nommée par son chemin relatif");
        Exiger(noms.Contains("PieceJointe1.pdf") && noms.Contains("1-Bilan Complet.pdf"), "les pièces sans préfixe PJ sont lues (RIG v2 ne lisait que PJ*.pdf)");

        var multi = Piece(f, "PieceJointe1.pdf");
        Exiger(multi is { Illisible: null, Pages.Count: 8 }, $"PieceJointe1.pdf : 8 pages lues ({multi?.Pages.Count}, {multi?.Illisible})");
        Exiger(multi?.Pages.All(p => !p.SansTexte) == true, "PieceJointe1.pdf : chaque page a son texte");
        Exiger(multi?.Pages[0].Texte.Contains("1 BILAN - ACTIF", StringComparison.Ordinal) == true && multi.Pages[0].Texte.Contains("TOTAL GÉNÉRAL 45 300", StringComparison.Ordinal),
               $"page 1 : son texte, accents compris (« {multi?.Pages[0].Texte} »)");
        Exiger(multi?.Pages[2].Texte.Contains("COMPTE DE RÉSULTAT", StringComparison.Ordinal) == true && multi.Pages[2].Texte.Contains("BILAN", StringComparison.Ordinal) == false,
               "page 3 : le texte de la page 3, pas celui des autres");
        Exiger(multi?.Pages.Select(p => p.Numero).SequenceEqual(Enumerable.Range(1, 8)) == true, "les pages sont numérotées 1 à 8");

        var pj232 = Piece(f, "PJ_232-1001-bilan_compte_de_resultat_et_annexes.pdf");
        Exiger(pj232 is { Illisible: null, Pages.Count: 6 }, $"PJ_232 : 6 pages ({pj232?.Pages.Count})");
        Exiger(pj232?.Pages[3] is { SansTexte: true, Texte: "", Illisible: "sans texte (scan ?)" }, $"PJ_232 page 4 (blanche) : « sans texte (scan ?) » ({pj232?.Pages[3].Illisible})");
        Exiger(pj232?.Pages[5] is { SansTexte: true, Texte: "" } p6 && p6.Illisible!.StartsWith("sans texte (scan ?)", StringComparison.Ordinal) && p6.Illisible.Contains("Docusign", StringComparison.Ordinal),
               $"PJ_232 page 6 (seulement le tampon DocuSign, comme les scans signés de RIG_DEV) : sans texte, le tampon nommé ({pj232?.Pages[5].Illisible})");
        Exiger(pj232?.Pages.Where(p => !p.SansTexte).Select(p => p.Numero).SequenceEqual([1, 2, 3, 5]) == true, "PJ_232 : jumeau, les pages 1, 2, 3, 5 ont leur texte");
        Exiger(pj232?.PagesIllisibles().ToList() is [var a, var b] && a.EndsWith("page 4 : sans texte (scan ?)", StringComparison.Ordinal) && b.Contains("page 6", StringComparison.Ordinal),
               $"PJ_232 : PagesIllisibles nomme les pages 4 et 6 ({string.Join(" ; ", pj232?.PagesIllisibles() ?? [])})");
    }

    private static void Illisibles(PiecesDuFlux f)
    {
        Console.WriteLine("=== pièces illisibles");
        var corrompu = Piece(f, "corrompu.pdf");
        Exiger(corrompu is { Pages.Count: 0, Reperages.Count: 0 } && corrompu.Illisible?.StartsWith("illisible : PDF corrompu", StringComparison.Ordinal) == true,
               $"corrompu.pdf : « illisible » avec la raison ({corrompu?.Illisible})");
        var tronque = Piece(f, "tronque.pdf");
        Exiger(tronque?.Illisible?.StartsWith("illisible : PDF corrompu", StringComparison.Ordinal) == true, $"tronque.pdf : « illisible » ({tronque?.Illisible})");
        var xml = Piece(f, "bordereau.xml");
        Exiger(xml?.Illisible?.StartsWith("illisible : pas un PDF (extension « .xml »", StringComparison.Ordinal) == true, $"bordereau.xml : « pas un PDF » ({xml?.Illisible})");
        Exiger(corrompu?.PagesIllisibles().SingleOrDefault()?.StartsWith("corrompu.pdf : illisible", StringComparison.Ordinal) == true, "corrompu.pdf : PagesIllisibles le nomme");
        var lisibles = f.Pieces.Count(p => p.Illisible is null);
        Exiger(lisibles == 16, $"jumeau : les 16 autres pièces s'ouvrent ({lisibles})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LE CLASSEMENT
    // ------------------------------------------------------------------------------------------------------------------------------

    private static string Lire(IEnumerable<Reperage> r) => string.Join(", ", r.Select(x => $"{x.Nature}@{x.Page}{(x.Sur ? "" : "?")}"));

    /// <summary>Les reperages SURS attendus d'une piece, exactement : (nature, page).</summary>
    private static void Surs(PiecesDuFlux f, string nom, params (NaturePiece Nature, int Page)[] attendus)
    {
        var p = Piece(f, nom);
        var surs = p?.Reperages.Where(r => r.Sur).Select(r => (r.Nature, r.Page)).OrderBy(x => x.Page).ThenBy(x => x.Nature).ToList() ?? [];
        var voulus = attendus.OrderBy(x => x.Page).ThenBy(x => x.Nature).ToList();
        Exiger(surs.SequenceEqual(voulus), $"{nom} : repérages sûrs {string.Join(", ", voulus.Select(x => $"{x.Nature}@{x.Page}"))} (lus : {Lire(p?.Reperages ?? [])})");
    }

    /// <summary>Les natures DOUTEUSES attendues d'une piece (sans reperage sur de cette nature), avec un mot de leur raison.</summary>
    private static void Douteux(PiecesDuFlux f, string nom, string raison, params NaturePiece[] natures)
    {
        var p = Piece(f, nom);
        foreach (var n in natures)
        {
            var r = p?.Reperages.Where(x => x.Nature == n).ToList() ?? [];
            Exiger(r.Count > 0 && r.All(x => !x.Sur && x.Doute!.Contains(raison, StringComparison.Ordinal)),
                   $"{nom} : {n} incertain, « {raison} » ({string.Join(" | ", r.Select(x => $"p{x.Page} {x.Doute}"))})");
        }
    }

    private static void Classement(PiecesDuFlux f)
    {
        Console.WriteLine("=== classement");
        const NaturePiece BA = NaturePiece.BilanActif, BP = NaturePiece.BilanPassif, CR = NaturePiece.CompteResultat, AN = NaturePiece.Annexe,
                          AF = NaturePiece.AffectationResultat, DC = NaturePiece.DeclarationConfidentialite, CAC = NaturePiece.RapportCommissaireComptes,
                          T5 = NaturePiece.TableauCinqExercices, INV = NaturePiece.Inventaire, AU = NaturePiece.Autre;

        // Le PDF multi-pieces sans code ni nom declare : le texte seul, chaque nature sur sa page.
        Surs(f, "PieceJointe1.pdf", (BA, 1), (BP, 2), (CR, 3), (AN, 4), (AF, 5), (T5, 6), (INV, 7), (CAC, 8));
        // Le code PJ_232 et les titres : chaque nature annoncee sur sa page ; « Le compte de resultat, presente... » (p5) n'est pas un titre.
        Surs(f, "PJ_232-1001-bilan_compte_de_resultat_et_annexes.pdf", (BA, 1), (BP, 2), (CR, 3), (AN, 5));
        Exiger(Piece(f, "PJ_232-1001-bilan_compte_de_resultat_et_annexes.pdf")?.Reperages.All(r => r.Sur) == true, "PJ_232 : jumeau, aucun doute quand chaque nature annoncée est lue");
        // Un scan : le code annonce, rien ne le confirme.
        Douteux(f, "PJ_103-1004-compte_de_resultat.pdf", "annoncé par le nom du fichier seul (code PJ_103", CR);
        Douteux(f, "PJ_103-1004-compte_de_resultat.pdf", "aucune page n'a de texte (scan ?)", CR);
        Exiger(Piece(f, "PJ_103-1004-compte_de_resultat.pdf")?.Reperages.Single().Phrase == "nom du fichier : PJ_103-1004-compte_de_resultat.pdf",
               "scan : la phrase d'un repérage par le nom est le nom du fichier, jamais une phrase prétendue de la page");
        Surs(f, "PJ_236-1002-pv_dassemblee_proposition_et_resolution_daffectation_du_resultat_votee.pdf", (AF, 1));
        // La declaration : « Annexe 1-5 a l'article A.123-61-1 » n'est pas une annexe ; « Compte de resultat » seul y est un doute.
        Surs(f, "PJ_146-1003-declaration_de_confidentialite.pdf", (DC, 1));
        Exiger(Piece(f, "PJ_146-1003-declaration_de_confidentialite.pdf")?.Reperages.Any(r => r.Nature == AN) == false, "déclaration : « Annexe 1-5 à l'article A. 123-61-1 » n'est pas une annexe");
        Douteux(f, "PJ_146-1003-declaration_de_confidentialite.pdf", "le nom annonce : code PJ_146", CR);
        // Le document de synthese liste les pieces : « autre », et ses « Compte de resultat » / « Bilan actif » ne sont que des doutes.
        Douteux(f, "PJ_99-1005-Document_de_Synthese_K0001_v1.pdf", "classé par le nom du fichier seul (code PJ_99", AU);
        Douteux(f, "PJ_99-1005-Document_de_Synthese_K0001_v1.pdf", "le nom annonce : code PJ_99", CR, BA);
        // La piece retiree ne prouve rien.
        Douteux(f, "REMOVED-PJ_102-1006-bilan_actif_passif.pdf", "pièce retirée du dépôt (préfixe REMOVED-)", BA, BP);
        Exiger(Piece(f, "REMOVED-PJ_102-1006-bilan_actif_passif.pdf")?.Reperages.Any(r => r.Nature == BA && r.Page == 1 && r.Phrase == "Bilan Actif") == true,
               "pièce retirée : le titre lu est gardé (page et phrase), avec son doute");
        // Le fichier assemble par RIG v2, declare dans DMTDCA_NOM_FICHIER : il peut tout porter ; ce que le texte ne montre pas reste un doute.
        Surs(f, "1-Bilan Complet.pdf", (BA, 1), (AF, 3));
        Douteux(f, "1-Bilan Complet.pdf", "v2.DEMAT_DCA.DMTDCA_NOM_FICHIER", BP, CR, AN);
        // Le rapport du commissaire qui joint le bilan : le bilan y est un doute.
        Surs(f, "PJ_235-1010-rapport_cac.pdf", (CAC, 1));
        Douteux(f, "PJ_235-1010-rapport_cac.pdf", "le nom annonce : code PJ_235", BA);
        Surs(f, "PJ_128-1008-tableau_resultats_des_5_derniers_exercices.pdf", (T5, 1));
        Surs(f, "PJ_105-1009-depot_de_linventaire.pdf", (INV, 1));
        Surs(f, "PJ_154-1011-bilan_de_publication_simplifiee.pdf", (BA, 1), (NaturePiece.BilanSimplifie, 1));
        Surs(f, "PJ_151-1012-compte_de_resultat_de_publication_simplifiee.pdf", (NaturePiece.CompteResultatSimplifie, 1));
        Exiger(Piece(f, "PJ_151-1012-compte_de_resultat_de_publication_simplifiee.pdf")?.Reperages.Any(r => r.Nature == CR) == false,
               "« Compte de résultat de publication simplifiée » n'est pas un compte de résultat complet");
        Surs(f, Path.Combine("regularisation", "PJ_104-1007-annexe_aux_comptes_annuels.pdf"), (AN, 1));
        // Les indices des formulaires 2050 / 2051 confirment le nom ; dans une annexe seule, ils ne prouvent pas le bilan (faux positif mesure).
        Surs(f, "PJ_233-1013-bilan_et_annexes.pdf", (BA, 1), (BP, 2));
        Douteux(f, "PJ_233-1013-bilan_et_annexes.pdf", "annoncé par le nom du fichier seul (code PJ_233", AN);
        Surs(f, "PJ_232-1014-bilan_compte_de_resultat_et_annexes.pdf", (AN, 1));
        Douteux(f, "PJ_232-1014-bilan_compte_de_resultat_et_annexes.pdf", "annoncé par le nom du fichier seul (code PJ_232", BA, BP, CR);

        // Chaque phrase d'un reperage SUR est un extrait exact de SA page (la preuve est verifiable).
        foreach (var p in f.Pieces)
            foreach (var r in p.Reperages.Where(r => r.Sur))
                Exiger(p.Pages.FirstOrDefault(x => x.Numero == r.Page)?.Texte.Contains(r.Phrase, StringComparison.Ordinal) == true,
                       $"{p.Fichier} : la phrase « {r.Phrase} » ({r.Nature}) est sur la page {r.Page}");
        foreach (var p in f.Pieces)
            foreach (var r in p.Reperages.Where(r => r.Phrase.StartsWith("nom du fichier : ", StringComparison.Ordinal)))
                Exiger(!r.Sur, $"{p.Fichier} : un repérage par le seul nom ({r.Nature}) porte un doute");

        // Le nom seul, sans fichier (codes, colonnes, mots).
        Exiger(ClassementPieces.AnnonceDuNom("PJ_232-422669146-bilan_compte_de_resultat_et_annexes.pdf", []) is { Origine: "code PJ_232" } a232
               && a232.Natures.SequenceEqual([BA, BP, CR, AN]), "l'exemple réel PJ_232-422669146-... annonce bilan actif, passif, compte de résultat et annexes");
        Exiger(ClassementPieces.AnnonceDuNom("NEW-PJ_236-1-pv.pdf", []) is { Retiree: false } n236 && n236.Natures.SequenceEqual([AF]), "NEW-PJ_236 : le code est lu malgré le préfixe NEW-");
        Exiger(ClassementPieces.AnnonceDuNom("3-Compte de résultat.pdf", [new FichierDeclare("DMTDCA_NOM_FICHIER_RESULTAT_CONFI", "3-Compte de résultat.pdf")])
               is { Origine: "v2.DEMAT_DCA.DMTDCA_NOM_FICHIER_RESULTAT_CONFI" } c && c.Natures.SequenceEqual([CR]), "un nom déclaré dans v2.DEMAT_DCA est classé par sa colonne");
        Exiger(ClassementPieces.AnnonceDuNom("2-Déclaration de confidentialité.pdf", []) is { Origine: "nom du fichier" } dn && dn.Natures.SequenceEqual([DC]),
               "jumeau : le même genre de nom, non déclaré, est classé par ses mots");
        Exiger(ClassementPieces.AnnonceDuNom("PJ_999-1-rapport_de_gestion.pdf", []) is { } inconnu && inconnu.Natures.SequenceEqual([NaturePiece.RapportGestion])
               && inconnu.Origine.Contains("code inconnu", StringComparison.Ordinal), "un code PJ inconnu : son libellé est lu comme un nom");
        Exiger(ClassementPieces.AnnonceDuNom("PieceJointe1.pdf", []) is null, "PieceJointe1.pdf n'annonce rien");
        Exiger(ClassementPieces.CodesPj.Count == 35, $"les 35 codes relevés sur le partage sont dans la table ({ClassementPieces.CodesPj.Count})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // DOSSIERS ABSENTS, VIDES ; REGLAGES ; LIMITES
    // ------------------------------------------------------------------------------------------------------------------------------

    private static async Task DossiersAsync(string racine, OptionsPieces options)
    {
        Console.WriteLine("=== dossiers absents ou vides");
        var lecteur = new LecturePdf(options.DossierDuGreffe(Greffe), options);
        var vide = await LireAsync(lecteur, 102);
        Exiger(vide is { Pieces.Count: 0 } && vide.Introuvables == "dossier vide : aucune pièce" && vide.Emplacement.EndsWith("0000000102", StringComparison.Ordinal),
               $"flux 102 (seulement Thumbs.db) : « dossier vide » ({vide.Introuvables}, {vide.Emplacement})");
        var videNu = await LireAsync(lecteur, 106);
        Exiger(videNu.Introuvables == "dossier vide : aucune pièce", $"flux 106 (dossier vide) : « dossier vide » ({videNu.Introuvables})");
        var absent = await LireAsync(lecteur, 103);
        Exiger(absent is { Pieces.Count: 0, Introuvables: "dossier absent" } && absent.Emplacement.EndsWith("0000000103", StringComparison.Ordinal),
               $"flux 103 : « dossier absent », avec son chemin ({absent.Introuvables}, {absent.Emplacement})");
        var greffe = await LireAsync(new LecturePdf(options.DossierDuGreffe("0000"), options), 101);
        Exiger(greffe.Introuvables?.StartsWith("dossier du greffe absent ou partage injoignable", StringComparison.Ordinal) == true,
               $"greffe 0000 : « partage injoignable » ({greffe.Introuvables})");
        var nonReglee = await LireAsync(new LecturePdf(null, new OptionsPieces()), 101);
        Exiger(nonReglee.Introuvables?.Contains("non réglée", StringComparison.Ordinal) == true && nonReglee.Introuvables.Contains(OptionsPieces.CleRacine, StringComparison.Ordinal),
               $"racine non réglée : la raison nomme le réglage ({nonReglee.Introuvables})");
        var nomsEnPanne = await LireAsync(new LecturePdf(options.DossierDuGreffe(Greffe), options, (_, _) => throw new InvalidOperationException("base injoignable")), 101);
        Exiger(nomsEnPanne.Introuvables?.Contains("base injoignable", StringComparison.Ordinal) == true, $"noms déclarés illisibles : raison, pas d'exception ({nomsEnPanne.Introuvables})");
    }

    private static void Reglages()
    {
        Console.WriteLine("=== réglages");
        static IConfiguration Config(params (string Cle, string Valeur)[] v)
            => new ConfigurationBuilder().AddInMemoryCollection(v.Select(x => new KeyValuePair<string, string?>(x.Cle, x.Valeur))).Build();

        var defaut = OptionsPieces.Lire(Config(), () => @"\\ged2.intranet.com\");
        Exiger(defaut.Racine == @"\\ged2.intranet.com\INTEGRATION_BILANS_DEMAT$", $"défaut : la racine de RIG v2, serveur du registre + INTEGRATION_BILANS_DEMAT$ ({defaut.Racine})");
        Exiger(defaut.OrigineRacine.Contains("PartageEditionServiceFichier", StringComparison.Ordinal), $"défaut : son origine nomme la clé de registre ({defaut.OrigineRacine})");
        Exiger(OptionsPieces.DossierDuFlux(defaut.DossierDuGreffe("9995")!, 89220) == @"\\ged2.intranet.com\INTEGRATION_BILANS_DEMAT$\9995\0000089220",
               "le flux 89220 de RIG_DEV : <racine>\\9995\\0000089220 (RigGreffe._GetRegistry + id.ToString(\"D10\"))");
        Exiger(defaut is { PagesMax: 200, TailleMaxOctets: 50L * 1024 * 1024 }, $"défaut : 200 pages, 50 Mo ({defaut.PagesMax}, {defaut.TailleMaxOctets})");

        var regle = OptionsPieces.Lire(Config(("AnalyseDepots:Pieces:Racine", @"D:\Pieces"), ("AnalyseDepots:Pieces:Greffes:3801", "9995"),
                                              ("AnalyseDepots:Pieces:PagesMax", "50"), ("AnalyseDepots:Pieces:TailleMaxMo", "10")), () => @"\\autre\");
        Exiger(regle is { Racine: @"D:\Pieces", PagesMax: 50, TailleMaxOctets: 10L * 1024 * 1024 } && regle.OrigineRacine == "réglage AnalyseDepots:Pieces:Racine",
               $"appsettings : la racine et les limites réglées priment sur le registre ({regle.Racine}, {regle.PagesMax}, {regle.TailleMaxOctets})");
        Exiger(regle.DossierDuGreffe("3801") == @"D:\Pieces\9995" && regle.DossierDuGreffe("0101") == @"D:\Pieces\0101",
               $"Greffes:3801 = 9995 (copie de dev de RIG_DEV) ; jumeau, 0101 garde son code ({regle.DossierDuGreffe("3801")}, {regle.DossierDuGreffe("0101")})");

        const string Variable = "AnalyseDepots__Pieces__Racine";
        Environment.SetEnvironmentVariable(Variable, @"E:\PiecesDev");
        try
        {
            var dev = OptionsPieces.Lire(new ConfigurationBuilder().AddEnvironmentVariables().Build(), () => null);
            Exiger(dev.Racine == @"E:\PiecesDev", $"variable d'environnement du dev {Variable} : lue ({dev.Racine})");
        }
        finally { Environment.SetEnvironmentVariable(Variable, null); }

        var rien = OptionsPieces.Lire(Config(), () => null);
        Exiger(rien.Racine is null && rien.DossierDuGreffe("9995") is null, "ni réglage ni registre : racine non réglée");
        var refus = false;
        try { OptionsPieces.Lire(Config(("AnalyseDepots:Pieces:PagesMax", "0")), () => null); } catch (InvalidOperationException) { refus = true; }
        Exiger(refus, "PagesMax = 0 est refusé au démarrage");
        Exiger(OptionsPieces.Lire(Config(("AnalyseDepots:Pieces:PagesMax", "1")), () => null).PagesMax == 1, "jumeau : PagesMax = 1 est accepté");
    }

    private static async Task LimitesAsync(string racine)
    {
        Console.WriteLine("=== limites");
        var dossierGreffe = Path.Combine(racine, Greffe);
        var options = new OptionsPieces { Racine = racine, PagesMax = 3 };
        var lu = await LireAsync(new LecturePdf(dossierGreffe, options), 104);
        var p = lu.Pieces.SingleOrDefault();
        Exiger(p is { Illisible: null, Pages.Count: 4 } && p.Pages.Take(3).All(x => !x.SansTexte), $"PagesMax = 3 : les pages 1 à 3 lues ({p?.Pages.Count})");
        Exiger(p?.Pages[3] is { Numero: 4, SansTexte: true } q && q.Illisible == "pages 4 à 5 non lues : au-delà de la limite de 3 pages (AnalyseDepots:Pieces:PagesMax)",
               $"la limite de pages est nommée, avec les pages non lues ({p?.Pages.ElementAtOrDefault(3)?.Illisible})");
        var tout = (await LireAsync(new LecturePdf(dossierGreffe, options with { PagesMax = 5 }), 104)).Pieces.SingleOrDefault();
        Exiger(tout is { Pages.Count: 5 } && tout.Pages.All(x => x.Illisible is null), $"jumeau : PagesMax = 5, les 5 pages lues, aucune limite ({tout?.Pages.Count})");

        var taille = new FileInfo(Path.Combine(dossierGreffe, "0000000104", "long.pdf")).Length;
        var gros = (await LireAsync(new LecturePdf(dossierGreffe, options with { PagesMax = 200, TailleMaxOctets = taille - 1 }), 104)).Pieces.SingleOrDefault();
        Exiger(gros?.Illisible is { } r && r.StartsWith("non lue : ", StringComparison.Ordinal) && r.Contains("au-delà de la limite de", StringComparison.Ordinal)
               && r.Contains(OptionsPieces.CleTaille, StringComparison.Ordinal) && gros.Pages.Count == 0, $"au-delà de la taille : non lue, la limite nommée ({gros?.Illisible})");
        var juste = (await LireAsync(new LecturePdf(dossierGreffe, options with { PagesMax = 200, TailleMaxOctets = taille }), 104)).Pieces.SingleOrDefault();
        Exiger(juste is { Illisible: null, Pages.Count: 5 }, $"jumeau : taille égale à la limite, lue ({juste?.Illisible})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LECTURE SEULE ; LA REGLE DE PRESENCE SUR UN REPERAGE SUR OU DOUTEUX
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void LectureSeule()
    {
        Console.WriteLine("=== lecture seule");
        string? refus = null;
        try { LectureV2.ExigerLecture(LecturePdf.RequeteFichiersDeclares); } catch (Exception ex) { refus = ex.Message; }
        Exiger(refus is null && LecturePdf.RequeteFichiersDeclares.Contains("FROM v2.DEMAT_DCA", StringComparison.Ordinal),
               $"la requête des noms déclarés est une lecture ({refus}) : {LecturePdf.RequeteFichiersDeclares}");
    }

    private static void Presence(PiecesDuFlux flux101)
    {
        Console.WriteLine("=== règle de présence (ReglesDca) sur le classement");
        var dossier = new DossierDca { Flux = new FluxDca { IdFlux = 101 } };
        ResultatControle Controle(PiecesDuFlux p, string id) => ReglesDca.Etage1(dossier, p, null).Single(r => r.Id == id);

        var scan = flux101 with { Pieces = [.. flux101.Pieces.Where(p => p.Fichier.StartsWith("PJ_103-", StringComparison.Ordinal))] };
        var douteux = Controle(scan, ReglesDca.PresenceCompteResultat);
        Exiger(douteux.Verdict == Verdict.JeNeSaisPas && douteux.Raison.Contains("classement incertain", StringComparison.Ordinal),
               $"compte de résultat annoncé par le seul nom d'un scan : Je ne sais pas, « classement incertain » ({douteux.Verdict} : {douteux.Raison})");
        var sur = Controle(flux101, ReglesDca.PresenceCompteResultat);
        Exiger(sur.Verdict == Verdict.Conforme && sur.Preuve?.DeTrouve.Page is > 0 && sur.Preuve.DeTrouve.Phrase?.Contains("COMPTE DE RÉSULTAT", StringComparison.Ordinal) == true,
               $"jumeau : le même flux avec un titre lu sur une page : Conforme, pièce + page + phrase ({sur.Verdict} : {sur.Preuve?.DeTrouve})");
        var retire = flux101 with { Pieces = [.. flux101.Pieces.Where(p => p.Fichier.StartsWith("REMOVED-", StringComparison.Ordinal))] };
        var bilanRetire = Controle(retire, ReglesDca.PresenceBilanActif);
        Exiger(bilanRetire.Verdict == Verdict.JeNeSaisPas && bilanRetire.Raison.Contains("pièce retirée", StringComparison.Ordinal),
               $"un bilan lu dans une pièce retirée ne prouve pas la présence ({bilanRetire.Verdict} : {bilanRetire.Raison})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // MODE OUTIL : UN VRAI FLUX DU PARTAGE
    // ------------------------------------------------------------------------------------------------------------------------------

    private static async Task<int> PartageAsync(string greffe, int id)
    {
        var options = OptionsPieces.Lire(new ConfigurationBuilder().AddEnvironmentVariables().Build());
        Console.WriteLine($"Racine : {options.Racine ?? "(non réglée)"} — {options.OrigineRacine}");
        var debut = DateTime.Now;
        var lu = await new LecturePdf(options.DossierDuGreffe(greffe), options).LireAsync(id, CancellationToken.None);
        Console.WriteLine($"Dossier : {lu.Emplacement} — {(lu.Introuvables is { } raison ? "INTROUVABLE : " + raison : $"{lu.Pieces.Count} pièce(s)")} — {(DateTime.Now - debut).TotalSeconds:0.0} s");
        foreach (var p in lu.Pieces)
        {
            var sansTexte = p.Pages.Count(x => x.SansTexte);
            Console.WriteLine($"- {p.Fichier} : {(p.Illisible ?? $"{p.Pages.Count} page(s), {sansTexte} sans texte")}");
            foreach (var r in p.Reperages)
                Console.WriteLine($"    {r.Nature} p{r.Page}{(r.Sur ? "" : " (doute : " + r.Doute + ")")} « {(r.Phrase.Length > 70 ? r.Phrase[..70] + "…" : r.Phrase)} »");
        }
        return lu.Introuvables is null ? 0 : 2;
    }
}

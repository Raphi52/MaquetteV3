using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Socle.AnalyseDepots;
using RigV3.Serveur.Socle.Greffes;

// LE BANC DU MOTEUR D'ANALYSE DES DCA DEMATERIALISES (lot 1 du plan-d1e0a60a ; cadrage : docs/analyse-dca/cadrage.md).
//
// Chaque dossier de Dossiers/ est un cas : dossier.json (ce que dit la base : DossierDca), pieces.json (les pieces simulees, texte page
// par page et classement : PiecesDuFlux ; absent = lecture des pieces non branchee), ia.json (les reponses simulees de la lecture IA, par
// id de question ; absent = lecture IA non branchee), attendu.json (l'etat, la synthese, le texte de reclamation, et POUR CHAQUE CONTROLE
// le verdict ET la preuve attendus). Le banc exige :
//   - chaque controle rendu est attendu, chaque controle attendu est rendu (rien d'ajoute ni de perdu en silence) ;
//   - le verdict ; pour Conforme / Non conforme / Sans objet, la preuve : trouve, source du trouve, attendu, source de l'attendu, toutes
//     les deux completes ; pour Je ne sais pas, la raison ; pour Non conforme, le motif de reclamation (ou son absence voulue) ;
//   - toute phrase citee d'une piece (preuve) est VRAIMENT sur la page citee de pieces.json ;
//   - aucune raison vide (jamais de silence).
// Puis : les pannes (lecteur de pieces ou IA qui leve, reponse sans citation, page sans texte citee, jugement qui leve), la lecture seule
// (chaque requete de DossierDca passe LectureV2.ExigerLecture ; aucun ordre d'ecriture vers v2.* dans Serveur/Socle/AnalyseDepots, et le
// detecteur trouve bien celui d'EcrivainComptesAnnuels.cs), le JSON INPI de DMTDCA_XMLT, la lecture des montants.
//
// Mode outil : « AnalyseDcaCheck.exe --exemple <id du flux> <fichier.md> » joue l'etage 1 sur un flux de la copie de dev
// (%LOCALAPPDATA%\RigV3\donnees-dev.json, base V3), en lecture seule, et ecrit le resultat lisible.

internal static class Programme
{
    private static readonly List<string> Echecs = [];
    private static int _ok;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static void Exiger(bool ok, string quoi)
    {
        if (ok) _ok++;
        else
        {
            Console.WriteLine("ECHEC : " + quoi);
            Echecs.Add(quoi);
        }
    }

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args is ["--exemple", var id, var sortie]) return await ExempleAsync(int.Parse(id, CultureInfo.InvariantCulture), sortie);

        var racine = Racine();
        var dossiers = Directory.GetDirectories(Path.Combine(racine, "tests", "AnalyseDcaCheck", "Dossiers")).Order(StringComparer.Ordinal).ToList();
        foreach (var nom in new[] { "1-conforme", "2-a-reclamer", "3-sans-pieces", "4-piece-sans-texte",
                                    // Les defauts corriges en dca-1.2.0 (lot 8), un dossier chacun : ils ne doivent pas disparaitre en silence.
                                    "5-niveau-mode-expert", "6-annule-et-remplace", "7-date-statutaire-changee", "8-denomination-ancienne",
                                    "9-denomination-inconnue-meme-siren", "10-debut-inpi-contredit-registre",
                                    // Les controles du lot 10 (dca-1.3.0) : frais, greffe competent, date imprimee -- avec 1-conforme, chacun a son
                                    // Conforme, son Non conforme et son « Je ne sais pas ».
                                    "11-frais-dus-siege-ailleurs-date-fausse", "12-societe-absente-du-registre",
                                    // Les controles du lot 11 (dca-1.4.0) : forme juridique, categorie de la declaration, article L.232-25,
                                    // compte de resultat publie -- Conforme dans 1-conforme, Non conforme ici, « Je ne sais pas » ci-dessous.
                                    "13-forme-categorie-article-resultat-publie" })
            Exiger(dossiers.Any(d => Path.GetFileName(d) == nom), $"le dossier d'essai « {nom} » existe");
        foreach (var d in dossiers) await JouerCasAsync(d);
        await PannesAsync(racine);
        LectureSeule(racine);
        JsonInpi();
        await DenominationsAsync(racine);
        Montants();
        await FraisAsync(racine);
        await GreffeAsync(racine);
        await DatesImprimeesAsync(racine);
        await FormeEtDeclarationAsync(racine);
        await ProcesVerbalAsync(racine);
        await SignatairesCapitalTailleAsync(racine);
        await TexteRecouvertAsync(racine);

        Console.WriteLine();
        Console.WriteLine(Echecs.Count == 0
            ? $"AnalyseDcaCheck : tout est vert ({_ok} vérifications, {dossiers.Count} dossiers d'essai)."
            : $"AnalyseDcaCheck : {Echecs.Count} echec(s) sur {_ok + Echecs.Count} vérifications.");
        return Echecs.Count == 0 ? 0 : 1;
    }

    /// <summary>La racine du depot : le premier parent qui porte tests/AnalyseDcaCheck/Dossiers.</summary>
    private static string Racine()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "tests", "AnalyseDcaCheck", "Dossiers"))) return d.FullName;
        throw new DirectoryNotFoundException("tests/AnalyseDcaCheck/Dossiers introuvable au-dessus de " + AppContext.BaseDirectory);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LES CAS
    // ------------------------------------------------------------------------------------------------------------------------------

    private sealed record ControleAttendu(string Verdict, string? Trouve, string? Source, string? Attendu, string? SourceAttendue, string? Raison, string? Motif);
    private sealed record CasAttendu(string? Description, string Etat, string? Raison, string? Synthese, List<string>? Reclamation,
                                     Dictionary<string, ControleAttendu> Controles);

    private static async Task JouerCasAsync(string dossierCas)
    {
        var cas = Path.GetFileName(dossierCas);
        Console.WriteLine($"=== {cas}");
        var dossier = JsonSerializer.Deserialize<DossierDca>(File.ReadAllText(Path.Combine(dossierCas, "dossier.json")), Json)!;
        var attendu = JsonSerializer.Deserialize<CasAttendu>(File.ReadAllText(Path.Combine(dossierCas, "attendu.json")), Json)!;
        var fichierPieces = Path.Combine(dossierCas, "pieces.json");
        var pieces = File.Exists(fichierPieces) ? JsonSerializer.Deserialize<PiecesDuFlux>(File.ReadAllText(fichierPieces), Json) : null;
        var fichierIa = Path.Combine(dossierCas, "ia.json");
        var ia = File.Exists(fichierIa) ? new LecteurIaEssai(JsonSerializer.Deserialize<Dictionary<string, ReponseEssai>>(File.ReadAllText(fichierIa), Json)!) : null;

        var moteur = new MoteurAnalyse(pieces is null ? null : new LecteurPiecesEssai(pieces), ia, ControlesBanc, () => new DateTime(2026, 12, 18, 12, 0, 0));
        var analyse = await moteur.AnalyserAsync(dossier, CancellationToken.None);

        Exiger(analyse.IdFlux == dossier.Flux.IdFlux && analyse.VersionMoteur == MoteurAnalyse.Version, $"{cas} : flux {dossier.Flux.IdFlux} et version {MoteurAnalyse.Version} gardés");
        Exiger(analyse.Etat.ToString() == attendu.Etat, $"{cas} : état {attendu.Etat} (rendu : {analyse.Etat})");
        if (attendu.Raison is { } raison) Exiger(analyse.Raison?.Contains(raison, StringComparison.Ordinal) == true, $"{cas} : raison « {raison} » (rendue : {analyse.Raison})");
        else Exiger(analyse.Raison is null, $"{cas} : pas de raison d'échec (rendue : {analyse.Raison})");
        Exiger(analyse.Synthese?.ToString() == attendu.Synthese, $"{cas} : synthèse {attendu.Synthese ?? "aucune"} (rendue : {analyse.Synthese?.ToString() ?? "aucune"})");
        if (attendu.Reclamation is null) Exiger(analyse.TexteReclamation is null, $"{cas} : aucun texte de réclamation (rendu : {analyse.TexteReclamation})");
        else
            foreach (var morceau in attendu.Reclamation)
                Exiger(analyse.TexteReclamation?.Contains(morceau, StringComparison.Ordinal) == true,
                       $"{cas} : le texte de réclamation contient « {morceau} »\n{analyse.TexteReclamation}");

        var rendus = analyse.Resultats.Select(r => r.Id).ToList();
        Exiger(rendus.Distinct().Count() == rendus.Count, $"{cas} : chaque contrôle n'est rendu qu'une fois");
        foreach (var id in rendus.Except(attendu.Controles.Keys)) Exiger(false, $"{cas} : le contrôle « {id} » est rendu sans être attendu (attendu.json à compléter)");
        foreach (var id in attendu.Controles.Keys.Except(rendus)) Exiger(false, $"{cas} : le contrôle « {id} » est attendu mais pas rendu");

        foreach (var r in analyse.Resultats)
        {
            if (!attendu.Controles.TryGetValue(r.Id, out var a)) continue;
            var ici = $"{cas} / {r.Id}";
            Exiger(r.Verdict.ToString() == a.Verdict, $"{ici} : verdict {a.Verdict} (rendu : {r.Verdict} -- {r.Raison})");
            Exiger(!string.IsNullOrWhiteSpace(r.Raison), $"{ici} : une raison, jamais un silence");
            Exiger(!string.IsNullOrWhiteSpace(r.Libelle) && !string.IsNullOrWhiteSpace(r.Theme), $"{ici} : libellé et thème");
            if (a.Raison is { } ra) Exiger(r.Raison.Contains(ra, StringComparison.Ordinal), $"{ici} : raison « {ra} » (rendue : {r.Raison})");
            if (r.Verdict == Verdict.JeNeSaisPas)
                Exiger(a.Raison is not null, $"{ici} : un « Je ne sais pas » doit avoir sa raison attendue dans attendu.json");
            else
            {
                Exiger(a.Trouve is not null && a.Source is not null && a.Attendu is not null && a.SourceAttendue is not null,
                       $"{ici} : la preuve attendue est complète dans attendu.json (trouve, source, attendu, sourceAttendue)");
                if (r.Preuve is not { } p) { Exiger(false, $"{ici} : un verdict {r.Verdict} porte sa preuve"); continue; }
                Exiger(p.DeTrouve.Complete && p.DAttendu.Complete, $"{ici} : les deux sources de la preuve sont complètes ({p.DeTrouve} / {p.DAttendu})");
                Contient(ici, "trouvé", p.Trouve, a.Trouve);
                Contient(ici, "source du trouvé", p.DeTrouve.ToString(), a.Source);
                Contient(ici, "attendu", p.Attendu, a.Attendu);
                Contient(ici, "source de l'attendu", p.DAttendu.ToString(), a.SourceAttendue);
            }
            if (r.Verdict == Verdict.NonConforme)
            {
                if (a.Motif == "aucun") Exiger(r.MotifReclamation is null, $"{ici} : alerte sans motif de réclamation (rendu : {r.MotifReclamation})");
                else if (a.Motif is { } m) Exiger(r.MotifReclamation?.Contains(m, StringComparison.Ordinal) == true, $"{ici} : motif « {m} » (rendu : {r.MotifReclamation})");
                else Exiger(false, $"{ici} : un Non conforme doit avoir son motif attendu (ou « aucun ») dans attendu.json");
            }
            else Exiger(r.MotifReclamation is null, $"{ici} : pas de motif hors Non conforme");
            // Une phrase citee est VRAIMENT sur sa page.
            foreach (var s in new[] { r.Preuve?.DeTrouve, r.Preuve?.DAttendu }.OfType<Source>().Where(s => s.Piece is not null))
            {
                var page = pieces?.Pieces.FirstOrDefault(x => x.Fichier == s.Piece)?.Pages.FirstOrDefault(x => x.Numero == s.Page);
                Exiger(page is not null && Espaces(page.Texte).Contains(Espaces(s.Phrase ?? "\u0000"), StringComparison.Ordinal),
                       $"{ici} : la phrase « {s.Phrase} » est sur la page {s.Page} de « {s.Piece} »");
            }
        }
        Console.WriteLine($"    {analyse.Etat}, {analyse.Synthese?.ToString() ?? "pas de synthèse"} : "
                          + string.Join(", ", analyse.Resultats.GroupBy(r => r.Verdict).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}")));
    }

    private static void Contient(string ici, string quoi, string rendu, string? attendu)
    {
        if (attendu is null) return;
        Exiger(rendu.Contains(attendu, StringComparison.Ordinal), $"{ici} : {quoi} contient « {attendu} » (rendu : « {rendu} »)");
    }

    private static string Espaces(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    // ------------------------------------------------------------------------------------------------------------------------------
    // LES LECTEURS SIMULES ET LES CONTROLES IA DU BANC
    // ------------------------------------------------------------------------------------------------------------------------------

    private sealed class LecteurPiecesEssai(PiecesDuFlux pieces) : ILecteurPieces
    {
        public Task<PiecesDuFlux> LireAsync(int idFlux, CancellationToken ct) => Task.FromResult(pieces);
    }

    private sealed record ReponseEssai(string Fichier, string? Reponse, int? Page, string? Citation, string? Valeur, string? Raison);

    /// <summary>La lecture IA simulee : la reponse de ia.json pour l'id de la question, si la piece recue est celle que la reponse vise (le
    /// moteur doit choisir la bonne piece) ; sinon « je ne sais pas » avec la raison.</summary>
    private sealed class LecteurIaEssai(Dictionary<string, ReponseEssai> reponses) : ILecteurIa
    {
        public Task<ReponseIa> RepondreAsync(QuestionIa question, PieceFlux piece, CancellationToken ct)
        {
            if (!reponses.TryGetValue(question.Id, out var r)) return Task.FromResult(ReponseIa.JeNeSaisPas($"le simulateur n'a pas de réponse à « {question.Id} »"));
            if (r.Fichier != piece.Fichier) return Task.FromResult(ReponseIa.JeNeSaisPas($"le simulateur attendait la pièce « {r.Fichier} », le moteur a donné « {piece.Fichier} »"));
            return Task.FromResult(r.Raison is { } raison ? ReponseIa.JeNeSaisPas(raison) : new ReponseIa(r.Reponse, r.Page, r.Citation, r.Valeur, null));
        }
    }

    /// <summary>Deux controles d'etage 2, pour le banc (le vrai catalogue est celui du lot 3, QuestionsDca.cs) : une question oui / non jugee
    /// par le code, et une valeur lue comparee a la base.</summary>
    private static readonly IReadOnlyList<ControleIa> ControlesBanc =
    [
        new("presence_signature", "Présence de la signature", "Signature", NaturePiece.AffectationResultat,
            new QuestionIa("presence_signature", "La page porte-t-elle la signature d'un dirigeant ? Répondez oui ou non et recopiez la mention.", FormeReponse.OuiNon),
            "Le procès-verbal d'approbation des comptes n'est pas signé.",
            (r, d) => r.Reponse?.Trim().Equals("oui", StringComparison.OrdinalIgnoreCase) == true
                ? new Jugement(Verdict.Conforme, "oui", Source.DeChamp("règle du banc : le procès-verbal porte une signature"), "le procès-verbal est signé")
                : new Jugement(Verdict.NonConforme, "oui", Source.DeChamp("règle du banc : le procès-verbal porte une signature"), "aucune signature lue sur la page")),
        new("verification_identifiant_entreprise", "SIREN imprimé sur le bilan", "Contrôle dossier", NaturePiece.BilanActif,
            new QuestionIa("verification_identifiant_entreprise", "Quel SIREN est imprimé sur cette page ? Recopiez la mention.", FormeReponse.Texte),
            "Le SIREN imprimé sur le bilan n'est pas celui de la société.",
            (r, d) =>
            {
                var lu = new string((r.Valeur ?? r.Reponse ?? "").Where(char.IsAsciiDigit).ToArray());
                var src = Source.DeChamp(d.ChampDossier("rcs.Dossier.Siren"));
                return lu == d.Dossier?.Siren ? new Jugement(Verdict.Conforme, d.Dossier.Siren, src, "le SIREN du bilan est celui du dossier")
                                              : new Jugement(Verdict.NonConforme, d.Dossier?.Siren ?? "(vide)", src, "le SIREN du bilan n'est pas celui du dossier");
            }),
    ];

    // ------------------------------------------------------------------------------------------------------------------------------
    // LES PANNES
    // ------------------------------------------------------------------------------------------------------------------------------

    private sealed class LecteurQuiLeve : ILecteurPieces
    {
        public Task<PiecesDuFlux> LireAsync(int idFlux, CancellationToken ct) => throw new IOException("partage \\\\srv\\INTEGRATION_BILANS_DEMAT$ injoignable");
    }

    private sealed class IaFixe(Func<QuestionIa, PieceFlux, ReponseIa> repondre) : ILecteurIa
    {
        public Task<ReponseIa> RepondreAsync(QuestionIa question, PieceFlux piece, CancellationToken ct) => Task.FromResult(repondre(question, piece));
    }

    private static async Task PannesAsync(string racine)
    {
        Console.WriteLine("=== pannes");
        DossierDca Dossier(string cas) => JsonSerializer.Deserialize<DossierDca>(File.ReadAllText(Path.Combine(racine, "tests", "AnalyseDcaCheck", "Dossiers", cas, "dossier.json")), Json)!;
        PiecesDuFlux Pieces(string cas) => JsonSerializer.Deserialize<PiecesDuFlux>(File.ReadAllText(Path.Combine(racine, "tests", "AnalyseDcaCheck", "Dossiers", cas, "pieces.json")), Json)!;
        ResultatControle De(Analyse a, string id) => a.Resultats.Single(r => r.Id == id);
        var conforme = Dossier("1-conforme");
        var piecesConformes = new LecteurPiecesEssai(Pieces("1-conforme"));

        // Le lecteur de pieces qui leve : analyse impossible, avec la raison.
        var a = await new MoteurAnalyse(new LecteurQuiLeve(), null).AnalyserAsync(conforme, CancellationToken.None);
        Exiger(a.Etat == EtatAnalyse.Impossible && a.Raison?.Contains("lecture des pièces en échec : partage") == true && a.Synthese is null,
               $"lecteur de pièces qui lève : « analyse impossible » et sa raison (rendu : {a.Etat}, {a.Raison})");

        // Sans lecteur de pieces : les controles de pieces ne savent pas, et le disent.
        a = await new MoteurAnalyse(null, null).AnalyserAsync(conforme, CancellationToken.None);
        Exiger(a.Etat == EtatAnalyse.Finie && De(a, ReglesDca.PresenceBilanActif) is { Verdict: Verdict.JeNeSaisPas, Raison: MoteurAnalyse.PiecesNonBranchees }
               && a.Synthese == Synthese.AReviser, $"sans lecteur de pièces : « {MoteurAnalyse.PiecesNonBranchees} », à revoir (rendu : {De(a, ReglesDca.PresenceBilanActif).Raison}, {a.Synthese})");

        // La lecture IA qui leve : « je ne sais pas » avec la raison, l'analyse continue.
        a = await new MoteurAnalyse(piecesConformes, new IaFixe((_, _) => throw new TimeoutException("délai de 30 s dépassé")), ControlesBanc).AnalyserAsync(conforme, CancellationToken.None);
        Exiger(De(a, "presence_signature") is { Verdict: Verdict.JeNeSaisPas } s1 && s1.Raison.Contains("lecture IA en échec : délai de 30 s dépassé"),
               $"IA qui lève : « Je ne sais pas : lecture IA en échec » (rendu : {De(a, "presence_signature").Raison})");
        // La taille (le code ne lit qu'une colonne du total et du chiffre d'affaires de ce dossier) attend les valeurs de la lecture IA : elle
        // ne sait pas, et dit pourquoi ; le capital, lu par le code sur le passif depuis dca-1.7.0 (lot 17), ne depend pas d'elle.
        Exiger(De(a, ReglesDca.Taille) is { Verdict: Verdict.JeNeSaisPas } s2 && s2.Raison.Contains("lecture IA en échec"),
               $"IA qui lève : la taille ne sait pas non plus (rendu : {De(a, ReglesDca.Taille).Raison})");
        Exiger(De(a, ReglesDca.CapitalSocial) is { Verdict: Verdict.Conforme, Etage: 1 },
               $"IA qui lève : le capital, lu par le code, reste tranché (rendu : {De(a, ReglesDca.CapitalSocial).Verdict} -- {De(a, ReglesDca.CapitalSocial).Raison})");
        Exiger(a.Etat == EtatAnalyse.Finie && a.Synthese == Synthese.AReviser, "IA qui lève : l'analyse est finie, à revoir");

        // Une reponse qui « sait » sans phrase citee n'est pas une reponse.
        a = await new MoteurAnalyse(piecesConformes, new IaFixe((_, _) => ReponseIa.Trouvee("oui", 1, " ")), ControlesBanc).AnalyserAsync(conforme, CancellationToken.None);
        Exiger(De(a, "presence_signature") is { Verdict: Verdict.JeNeSaisPas } s3 && s3.Raison.Contains("sans page ou sans phrase citée"),
               $"réponse sans citation : « Je ne sais pas » (rendu : {De(a, "presence_signature").Verdict} -- {De(a, "presence_signature").Raison})");
        // Son jumeau : la meme reponse AVEC sa phrase est acceptee.
        a = await new MoteurAnalyse(piecesConformes, new IaFixe((_, _) => ReponseIa.Trouvee("oui", 1, "Le Président, Jean DUPONT (signé)")), ControlesBanc)
            .AnalyserAsync(conforme, CancellationToken.None);
        Exiger(De(a, "presence_signature").Verdict == Verdict.Conforme, $"jumeau : la réponse avec sa phrase citée est jugée (rendu : {De(a, "presence_signature").Verdict})");

        // Une reponse qui cite une page sans texte (le scan de la page 2) : « je ne sais pas ».
        a = await new MoteurAnalyse(new LecteurPiecesEssai(Pieces("4-piece-sans-texte")), new IaFixe((_, _) => ReponseIa.Trouvee("444555666", 2, "SIREN 444 555 666")), ControlesBanc)
            .AnalyserAsync(Dossier("4-piece-sans-texte"), CancellationToken.None);
        Exiger(De(a, "verification_identifiant_entreprise") is { Verdict: Verdict.JeNeSaisPas } s4 && s4.Raison.Contains("page 2 de « 1-Bilan Complet.pdf », qui n'a pas de texte"),
               $"réponse qui cite une page sans texte : « Je ne sais pas » (rendu : {De(a, "verification_identifiant_entreprise").Raison})");

        // Un jugement qui leve : « je ne sais pas : erreur du contrôle », les autres controles tournent.
        ControleIa casse = ControlesBanc[0] with { Id = "jugement_qui_leve", Juger = (_, _) => throw new InvalidOperationException("règle cassée") };
        a = await new MoteurAnalyse(piecesConformes, new IaFixe((_, _) => ReponseIa.Trouvee("oui", 1, "Le Président, Jean DUPONT (signé)")), [casse])
            .AnalyserAsync(conforme, CancellationToken.None);
        Exiger(De(a, "jugement_qui_leve") is { Verdict: Verdict.JeNeSaisPas } s5 && s5.Raison.Contains("erreur du contrôle : InvalidOperationException : règle cassée")
               && De(a, ReglesDca.Siren).Verdict == Verdict.Conforme, "jugement qui lève : « Je ne sais pas : erreur du contrôle », les autres tournent");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LA LECTURE SEULE
    // ------------------------------------------------------------------------------------------------------------------------------

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "SYSLIB1045", Justification = "banc")]
    private static void LectureSeule(string racine)
    {
        Console.WriteLine("=== lecture seule");
        Exiger(DossierDca.Requetes.Count >= 6, $"DossierDca expose ses requêtes ({DossierDca.Requetes.Count})");
        foreach (var q in DossierDca.Requetes)
        {
            string? refus = null;
            try { LectureV2.ExigerLecture(q); } catch (Exception ex) { refus = ex.Message; }
            Exiger(refus is null, $"requête de DossierDca acceptée par LectureV2.ExigerLecture ({refus}) :\n{q}");
        }
        // Le reglage de schema (SchemaDca.RigV2, lot 8) : les memes requetes, sur les tables dbo.* d'une base RIG v2, sans aucune table V3.
        var rigV2 = DossierDca.Requetes.Where(q => q.Contains("dbo.", StringComparison.Ordinal)).ToList();
        Exiger(rigV2.Count == DossierDca.Requetes.Count / 2, $"chaque requête de DossierDca a sa forme RIG v2 ({rigV2.Count} sur {DossierDca.Requetes.Count})");
        foreach (var q in rigV2)
            Exiger(!q.Contains("rec.", StringComparison.Ordinal) && !q.Contains("v2.", StringComparison.Ordinal), $"requête RIG v2 sans table V3 ni schéma v2 :\n{q}");
        // Jumeau refuse : un ordre qui ecrit est bien refuse par la meme garde.
        var refuse = false;
        try { LectureV2.ExigerLecture("UPDATE v2.DEMAT_DCA SET DMTDCA_ARCHIVAGE_ETAT = '1' WHERE DMTDCA_ID_DMTDCA = 1"); } catch (Exception) { refuse = true; }
        Exiger(refuse, "jumeau : LectureV2.ExigerLecture refuse un UPDATE v2.DEMAT_DCA");

        var ecrit = new Regex(@"\b(INSERT\s+INTO|UPDATE|DELETE\s+FROM|MERGE(\s+INTO)?|TRUNCATE\s+TABLE|DROP\s+TABLE|ALTER\s+TABLE)\s+v2\.|(EcrireAsync|InsererAsync)\s*\(\s*""[^""]*v2\.",
                              RegexOptions.IgnoreCase);
        var fichiers = Directory.GetFiles(Path.Combine(racine, "Serveur", "Socle", "AnalyseDepots"), "*.cs");
        Exiger(fichiers.Length >= 4, $"les fichiers du moteur sont lus ({fichiers.Length})");
        foreach (var f in fichiers)
            foreach (Match m in ecrit.Matches(File.ReadAllText(f)))
                Exiger(false, $"{Path.GetFileName(f)} écrit dans v2.* : « {m.Value} »");
        var temoin = File.ReadAllText(Path.Combine(racine, "Serveur", "Socle", "EcransGeneres", "EcrivainComptesAnnuels.cs"));
        Exiger(ecrit.IsMatch(temoin), "jumeau : le détecteur trouve l'UPDATE v2.DEMAT_DCA d'EcrivainComptesAnnuels.cs (il n'est pas aveugle)");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LE JSON INPI (DMTDCA_XMLT) ET LES MONTANTS
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void JsonInpi()
    {
        Console.WriteLine("=== JSON INPI");
        const string AvecJsonComplet = """
            <?xml version="1.0" encoding="utf-16"?>
            <DcaInpi xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <JsonComplet>{"id":12,"annualAccount":{"siren":"123456789","companyName":"Boulangerie des Essais","content":{"comptesAnnuels":{"dateCloture":"2024-12-31","dateDebutExerciceComptable":"2024-01-01","niveauConfidentialite":"2","compteBilan":{"confidentiel":false},"compteResultat":{"confidentiel":true},"nbSalarie":12,"interventionCAC":false}}}}</JsonComplet>
              <id>12</id>
            </DcaInpi>
            """;
        var i = FluxInpi.Lire(AvecJsonComplet);
        Exiger(i is { Lu: true, Siren: "123456789", Denomination: "Boulangerie des Essais", NiveauConfidentialite: 2, BilanConfidentiel: false, ResultatConfidentiel: true,
                      NbSalaries: 12, InterventionCac: false } && i.DateCloture == new DateTime(2024, 12, 31) && i.DateDebut == new DateTime(2024, 1, 1),
               $"XMLT avec JsonComplet : lu ({JsonSerializer.Serialize(i, Json)})");
        const string SansJsonComplet = """
            <DcaInpi><id>13</id><annualAccount><siren>111222333</siren><companyName>Garage</companyName><content><comptesAnnuels>
              <dateCloture>2023-12-31T00:00:00</dateCloture><niveauConfidentialite>1</niveauConfidentialite><depotSimplifie>false</depotSimplifie>
              <compteBilan><confidentiel>true</confidentiel></compteBilan></comptesAnnuels></content></annualAccount></DcaInpi>
            """;
        i = FluxInpi.Lire(SansJsonComplet);
        Exiger(i is { Lu: true, Siren: "111222333", NiveauConfidentialite: 1, BilanConfidentiel: true, DepotSimplifie: false } && i.DateCloture == new DateTime(2023, 12, 31),
               $"XMLT sans JsonComplet : lu dans ses éléments ({JsonSerializer.Serialize(i, Json)})");
        // Le mode expert (22 588 des 22 724 depots tranches de RIG_DEV, lot 8) : ni compteBilan ni compteResultat, les cases sont dans modeExpert ;
        // nouveauDepot = l'« annule et remplace » (le « redepose » de RIG v2). Extrait du JSON du flux 88867 de RIG_DEV.
        const string Expert = """
            <?xml version="1.0" encoding="utf-8"?>
            <DcaInpi><JsonComplet>{"annualAccount":{"siren":"123456789","companyName":"X","content":{"comptesAnnuels":{"dateCloture":"2025-08-31","depotSimplifie":false,"nouveauDepot":true,"niveauConfidentialite":"1","depotModeExpert":true,"modeExpert":{"compteType":"1","depotRectificatif":true,"confidentialityStatement":true,"confidentialityIncomeStatement":false,"depotSimplifie":false},"compteBilan":null,"compteResultat":null}}}}</JsonComplet></DcaInpi>
            """;
        i = FluxInpi.Lire(Expert);
        Exiger(i is { Lu: true, NiveauConfidentialite: 1, BilanConfidentiel: null, ResultatConfidentiel: null, ModeExpert: true, ExpertBilanConfidentiel: true,
                      ExpertResultatConfidentiel: false, ExpertDepotSimplifie: false, NouveauDepot: true, DepotRectificatif: true },
               $"XMLT en mode expert : cases de modeExpert et nouveau dépôt lus ({JsonSerializer.Serialize(i, Json)})");
        Exiger(FluxInpi.Lire(AvecJsonComplet) is { ModeExpert: null, ExpertBilanConfidentiel: null, NouveauDepot: null },
               "jumeau : hors mode expert, les cases du mode expert restent vides");
        // Le panier paye au guichet unique (lot 10) : montants en centimes, destinataire. Extrait du JSON du flux 88681 de RIG_DEV.
        const string Panier = """
            <DcaInpi><JsonComplet>{"annualAccount":{"siren":"792842577","companyName":"W","content":{"comptesAnnuels":{"dateCloture":"2023-03-31"}},"carts":[{"cartRates":[{"amount":2500,"recipientCode":"G3801","rate":{"code":"BO025","label":"BODACC(25)"}},{"amount":1276,"recipientCode":"G3801","rate":{"code":"AC102","label":"Dépôt des comptes annuels"}}],"total":4477,"paymentDate":"2026-03-23T09:13:56+01:00","status":"PAID"}]}}</JsonComplet></DcaInpi>
            """;
        i = FluxInpi.Lire(Panier);
        Exiger(i.Paiements is [{ Statut: "PAID", Total: 44.77m, Lignes: [{ Code: "BO025", Montant: 25m, Destinataire: "G3801" }, { Code: "AC102", Montant: 12.76m }] } p]
               && p.Le == new DateTime(2026, 3, 23), $"panier payé du JSON INPI lu, en euros ({JsonSerializer.Serialize(i.Paiements, Json)})");
        Exiger(FluxInpi.Lire(AvecJsonComplet).Paiements.Count == 0, "jumeau : sans panier, aucun paiement");
        Exiger(FluxInpi.Lire(null) is { Lu: false, Raison: { } r1 } && r1.Contains("DMTDCA_XMLT vide"), "XMLT vide : pas lu, et pourquoi");
        Exiger(FluxInpi.Lire("<DcaInpi><annualAccount>") is { Lu: false, Raison: { } r2 } && r2.Contains("illisible"), "XMLT tronqué : pas lu, « illisible »");
        Exiger(FluxInpi.Lire("<DcaInpi><id>1</id></DcaInpi>") is { Lu: false, Raison: { } r3 } && r3.Contains("annualAccount"), "XMLT sans annualAccount : pas lu, et pourquoi");
    }

    /// <summary>La comparaison des denominations (ReglesDca.MemeNom, lot 8), sur les cas de RIG_DEV valides par le greffier ; et le refus
    /// jumeau du dossier 9 : le meme nom inconnu, mais un SIREN different du dossier, reste Non conforme, avec son motif.</summary>
    private static async Task DenominationsAsync(string racine)
    {
        Console.WriteLine("=== dénominations");
        foreach (var (declaree, registre) in new[]
                 {
                     ("SEMINAIRE  REUSSITE  RECEP RESTAUR", "2S3R Service, Séminaire, Réussite, Réception, Restauration."), // flux 89171
                     ("GRENOBLE RODAGE INDUSTRIE", "GRENOBLE RODAGE INDUSTRIE - G.R.I."),                                    // flux 89172
                     ("SOCIETE COOPERATIVE VERCORS LAIT", "\"Coopérative Vercors Lait\" société coopérative agricole"),      // flux 67473
                     ("Boulangerie des Essais SAS", "BOULANGERIE DES ESSAIS"),
                 })
            Exiger(ReglesDca.MemeNom(declaree, registre), $"« {declaree} » et « {registre} » : même nom");
        foreach (var (declaree, registre) in new[]
                 {
                     ("LIGHT PARTY EVENTS", "ESPACE MIDINETTE"),      // flux 89133 : un autre nom
                     ("MARIE", "LES JARDINS DE MARIE"),               // un seul mot ne suffit pas a dire « meme nom »
                     ("GARAGE DU NORD", "GARAGE DU SUD"),
                     ("RE AUT", "REVERA AUTOMOBILES"),                // un debut de moins de trois lettres ne compte pas
                 })
            Exiger(!ReglesDca.MemeNom(declaree, registre), $"jumeau : « {declaree} » et « {registre} » ne sont pas le même nom");

        var cas = Path.Combine(racine, "tests", "AnalyseDcaCheck", "Dossiers", "9-denomination-inconnue-meme-siren");
        var dossier = JsonSerializer.Deserialize<DossierDca>(File.ReadAllText(Path.Combine(cas, "dossier.json")), Json)!;
        var autre = dossier with { Flux = dossier.Flux with { Siren = "999888777" }, Inpi = dossier.Inpi with { Siren = "999888777" } };
        var analyse = await new MoteurAnalyse(null, null).AnalyserAsync(autre, CancellationToken.None);
        var r = analyse.Resultats.Single(x => x.Id == ReglesDca.Denomination);
        Exiger(r is { Verdict: Verdict.NonConforme, MotifReclamation.Length: > 0 },
               $"jumeau refusé du dossier 9 : même nom inconnu, SIREN différent du dossier → Non conforme avec motif (rendu : {r.Verdict}, {r.Raison})");
    }

    private static void Montants()
    {
        Console.WriteLine("=== montants");
        foreach (var (texte, attendu) in new (string, decimal?)[]
                 {
                     ("1 234 567,89", 1234567.89m), ("1.234.567,89", 1234567.89m), ("1234567.89", 1234567.89m), ("1,234,567", 1234567m),
                     ("-12 345", -12345m), ("(12 345)", -12345m), ("12 345 €", 12345m), ("850000", 850000m), ("45 230,5", 45230.5m),
                     ("abc", null), ("", null), ("12-34", null),
                 })
            Exiger(ReglesDca.LireMontant(texte) == attendu, $"montant « {texte} » = {attendu?.ToString(CultureInfo.InvariantCulture) ?? "illisible"} (lu : {ReglesDca.LireMontant(texte)})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LOT 10 : FRAIS A REGLER, GREFFE COMPETENT, DATE IMPRIMEE (dca-1.3.0)
    // ------------------------------------------------------------------------------------------------------------------------------

    private static DossierDca DossierEssai(string racine, string cas)
        => JsonSerializer.Deserialize<DossierDca>(File.ReadAllText(Path.Combine(racine, "tests", "AnalyseDcaCheck", "Dossiers", cas, "dossier.json")), Json)!;

    private static PiecesDuFlux PiecesEssai(string racine, string cas)
        => JsonSerializer.Deserialize<PiecesDuFlux>(File.ReadAllText(Path.Combine(racine, "tests", "AnalyseDcaCheck", "Dossiers", cas, "pieces.json")), Json)!;

    private static async Task<ResultatControle> ControleAsync(DossierDca d, string id, PiecesDuFlux? pieces = null)
        => (await new MoteurAnalyse(pieces is null ? null : new LecteurPiecesEssai(pieces), null).AnalyserAsync(d, CancellationToken.None)).Resultats.Single(r => r.Id == id);

    /// <summary>verification_frais_dca : la base lue A L'ARRIVEE du flux. Les variantes du dossier 11 (une relance S et une injonction IDCA non
    /// facturees, le greffe facture les relances) : chaque refus a son jumeau accepte.</summary>
    private static async Task FraisAsync(string racine)
    {
        Console.WriteLine("=== frais à régler (verification_frais_dca)");
        var d = DossierEssai(racine, "11-frais-dus-siege-ailleurs-date-fausse");
        var ex = d.Exercices.Single(e => e.Id == 12);
        var dil = ex.Diligence!;
        DossierDca Avec(DiligenceDca g, string? facturer = "1") => d with
        {
            FacturerRelances = facturer,
            Exercices = [.. d.Exercices.Select(e => e.Id == 12 ? e with { Diligence = g } : e)],
        };
        var relance = dil.Relances[0];
        var injonction = dil.Relances[1];
        var arrivee = d.Flux.DateCreation!.Value;

        var r = await ControleAsync(d, ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.NonConforme, MotifReclamation: { } m } && m.Contains("relance n° 1 du 10/02/2025") && m.Contains("injonction de déposer les comptes n° 2025/00123"),
               $"relance et injonction non facturées : non conforme, le motif nomme les deux frais (rendu : {r.Verdict}, {r.MotifReclamation})");
        // La relance facturee par la demande de ce flux (article RCSDCA1 de son numero) etait due a son arrivee.
        r = await ControleAsync(Avec(dil with { Relances = [relance with { Facturee = true, FactureeParLaDemande = true }] }), ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.NonConforme, MotifReclamation: { } m2 } && m2.Contains("facturés depuis par la demande de ce flux"),
               $"relance facturée depuis par la demande du flux : due à son arrivée, non conforme (rendu : {r.Verdict}, {r.Raison})");
        // Facturee hors de cette demande, diligence close APRES l'arrivee : la base ne dit plus si elle l'etait deja.
        var close = dil with { Etat = "9", DateRegularisation = arrivee.AddDays(20), Relances = [relance with { Facturee = true }] };
        r = await ControleAsync(Avec(close), ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("l'étaient-ils déjà"), $"relance facturée hors de la demande, diligence close après l'arrivée : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        // Jumeau : la meme, diligence close AVANT l'arrivee : deja facturee, conforme.
        r = await ControleAsync(Avec(close with { DateRegularisation = arrivee.AddDays(-20) }), ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.Conforme } && r.Raison.Contains("déjà facturée avant l'arrivée du flux"), $"jumeau : facturée avant l'arrivée, conforme (rendu : {r.Verdict}, {r.Raison})");
        // L'injonction facturee par la cloture de la diligence, apres l'arrivee (DiligenceRcs.cs:503) : due a l'arrivee.
        r = await ControleAsync(Avec(close with { Relances = [injonction with { Facturee = true }] }), ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.NonConforme } && r.MotifReclamation!.Contains("retrait du rôle"), $"injonction facturée à la clôture de la diligence, après l'arrivée : due (rendu : {r.Verdict}, {r.Raison})");
        // Une relance posterieure a l'arrivee n'est pas due par ce depot.
        r = await ControleAsync(Avec(dil with { Relances = [relance with { Date = arrivee.AddDays(3) }] }), ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.Conforme }, $"relance faite après l'arrivée du flux : pas due, conforme (rendu : {r.Verdict}, {r.Raison})");
        // Le greffe ne facture pas les relances (SDCA_FACTURER_RELANCE) : seule l'injonction reste due ; sans elle, conforme.
        r = await ControleAsync(Avec(dil, facturer: "0"), ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.NonConforme, MotifReclamation: { } m3 } && !m3.Contains("relance n° 1") && m3.Contains("retrait du rôle"),
               $"le greffe ne facture pas les relances : l'injonction seule est réclamée (rendu : {r.MotifReclamation})");
        r = await ControleAsync(Avec(dil with { Relances = [relance] }, facturer: null), ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.Conforme } && r.Raison.Contains("le greffe ne facture pas les relances"), $"jumeau : réglage absent, relance non facturée par le greffe : conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(Avec(dil with { Relances = [relance] }) with { ReglageIllisible = "réglage SDCA_FACTURER_RELANCE illisible : objet inconnu" }, ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("illisible"), $"réglage illisible : je ne sais pas, jamais conforme (rendu : {r.Verdict}, {r.Raison})");
        // Seules les relances 1 et 2 se facturent (RCSDCA1, RCSDCA2) : une 3e relance non facturee n'est pas due.
        var s = relance with { Facturee = true };
        r = await ControleAsync(Avec(dil with { Relances = [s, s with { NumOrdre = 2 }, relance with { NumOrdre = 3 }] }), ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.Conforme } && r.Raison.Contains("seules les relances 1 et 2"), $"3e relance non facturée : pas un article RCSDCA, conforme (rendu : {r.Verdict}, {r.Raison})");
        // La diligence dit une relance faite, mais la base n'en garde aucune (copie de dev tronquee) : je ne sais pas.
        r = await ControleAsync(Avec(dil with { Relances = [] }), ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("n'en garde aucune"), $"relances absentes de la base, état de relance 4 : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        // Le panier paye porte une ligne de relance : a rapprocher, jamais une reclamation.
        var paye = d with { Inpi = d.Inpi with { Paiements = [.. d.Inpi.Paiements, new PaiementInpi { Statut = "PAID", Lignes = [new LignePaiement { Code = "RL001", Libelle = "Frais de relance", Montant = 2.80m }] }] } };
        r = await ControleAsync(paye, ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("à rapprocher"), $"une ligne de relance payée au guichet unique : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        // Un flux hors guichet unique (CREFO) : sans objet.
        r = await ControleAsync(d with { Flux = d.Flux with { Emetteur = "CREFO", Origine = "CREFO_DCA" } }, ReglesDca.Frais);
        Exiger(r is { Verdict: Verdict.SansObjet, Preuve: not null }, $"flux hors guichet unique : sans objet (rendu : {r.Verdict}, {r.Raison})");
    }

    /// <summary>verification_greffe : le siege a l'etranger, le siege inscrit apres l'arrivee, l'etablissement principal d'un dossier sans
    /// siege, le guichet unique qui paie un autre greffe.</summary>
    private static async Task GreffeAsync(string racine)
    {
        Console.WriteLine("=== greffe compétent (verification_greffe)");
        var d = DossierEssai(racine, "1-conforme");
        var dossier = d.Dossier!;
        var r = await ControleAsync(d with { Dossier = dossier with { SiegeGreffe = "9999", SiegeVille = "" } }, ReglesDca.GreffeCompetent);
        Exiger(r is { Verdict: Verdict.Conforme } && r.Raison.Contains("étranger"), $"siège à l'étranger (9999) : conforme (rendu : {r.Verdict}, {r.Raison})");
        var secondaire = dossier with { SiegeType = "HRM", SiegeGreffe = "7501", SiegeVille = "PARIS", TypeRcs = "B2" };
        r = await ControleAsync(d with { Dossier = secondaire }, ReglesDca.GreffeCompetent);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas, Preuve: not null } && r.Raison.Contains("greffe 7501 (PARIS)"), $"siège dans un autre ressort : je ne sais pas, jamais non conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d with { Dossier = secondaire with { SiegeDebut = d.Flux.DateCreation!.Value.AddDays(30) } }, ReglesDca.GreffeCompetent);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("après l'arrivée du flux"), $"siège inscrit après l'arrivée du flux : je ne sais pas (rendu : {r.Raison})");
        var sansSiege = dossier with { SiegeType = "", SiegeGreffe = "", SiegeVille = "", TypeRcs = "A1", PrincipalType = "EPP", PrincipalGreffe = "3801" };
        r = await ControleAsync(d with { Dossier = sansSiege }, ReglesDca.GreffeCompetent);
        Exiger(r is { Verdict: Verdict.Conforme } && r.Raison.Contains("établissement principal"), $"personne physique, établissement principal dans le ressort : conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d with { Dossier = sansSiege with { PrincipalGreffe = "7401" } }, ReglesDca.GreffeCompetent);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas }, $"jumeau : établissement principal hors du ressort : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d with { Dossier = sansSiege with { PrincipalType = "", PrincipalGreffe = "" } }, ReglesDca.GreffeCompetent);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("ni siège ni établissement principal"), $"ni siège ni établissement : je ne sais pas (rendu : {r.Raison})");
        var ailleurs = d.Inpi with { Paiements = [new PaiementInpi { Statut = "PAID", Lignes = [new LignePaiement { Code = "AC102", Montant = 12.76m, Destinataire = "G6901" }] }] };
        r = await ControleAsync(d with { Inpi = ailleurs }, ReglesDca.GreffeCompetent);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("adresse ce dépôt au greffe 6901"), $"le guichet unique paie un autre greffe : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d with { Greffe = null }, ReglesDca.GreffeCompetent);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas }, $"greffe de la base non lu : je ne sais pas, jamais conforme (rendu : {r.Verdict})");
    }

    /// <summary>verification_date_piece : les tournures lues (et celles qui ne sont pas une cloture), la colonne de l'exercice precedent, la
    /// page lue par reconnaissance de texte.</summary>
    private static async Task DatesImprimeesAsync(string racine)
    {
        Console.WriteLine("=== date de clôture imprimée (verification_date_piece)");
        foreach (var (ligne, attendue) in new (string, string?)[]
                 {
                     ("BILAN ACTIF - Exercice clos le 31/12/2024", "31/12/2024"),
                     ("Période du 01/01/2024 au 31/12/2024 - Edité le 15/03/2025", "31/12/2024"),
                     ("Bilan au 31 décembre 2024", "31/12/2024"),
                     ("Comptes annuels arrêtés au 30.06.24", "30/06/2024"),
                     ("Date de clôture : 31-12-2024", "31/12/2024"),
                     ("Exercice N 31/12/2024   Exercice N-1 31/12/2023", "31/12/2024"),
                     ("Exercice du 1er janvier 2024 au 31 décembre 2024", "31/12/2024"),
                     ("Edité le 15/03/2025", null),
                     ("Echéance de l'emprunt au 31/12/2027", null),
                     ("Exercice clos le 31/12/223", null),
                     ("Exercice clos le 31/02/2024", null),
                 })
        {
            var lues = ReglesDca.DatesDeCloture(ligne).Select(x => x.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)).ToList();
            Exiger(attendue is null ? lues.Count == 0 : lues.FirstOrDefault() == attendue && ligne.Contains(ReglesDca.DatesDeCloture(ligne).First().Phrase, StringComparison.Ordinal),
                   $"« {ligne} » : {attendue ?? "aucune date de clôture"} (lu : {string.Join(", ", lues)})");
        }
        var d = DossierEssai(racine, "11-frais-dus-siege-ailleurs-date-fausse");
        var pieces = PiecesEssai(racine, "11-frais-dus-siege-ailleurs-date-fausse");
        PiecesDuFlux Pages(Func<PagePiece, PagePiece> f) => pieces with { Pieces = [.. pieces.Pieces.Select(p => p with { Pages = [.. p.Pages.Select(f)] })] };
        // La meme date fausse, lue par reconnaissance de texte : un chiffre mal lu se verifie, je ne sais pas.
        var r = await ControleAsync(d, ReglesDca.DatePiece, Pages(p => p with { Reconnaissance = "lue par reconnaissance de texte (confiance 71 %)" }));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("reconnaissance de texte"), $"date fausse lue par reconnaissance de texte : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        // Seule la colonne de l'exercice precedent (31/12/2023, l'exercice 11 du registre) : je ne sais pas.
        r = await ControleAsync(d, ReglesDca.DatePiece, Pages(p => p with { Texte = p.Texte.Replace("30/06/2024", "31/12/2023").Replace("01/07/2023", "01/01/2023") }));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("autre exercice"), $"seule la clôture de l'exercice précédent : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        // Jumeau accepte : la cloture deposee imprimee a cote de la colonne precedente : conforme, la page citee.
        r = await ControleAsync(d, ReglesDca.DatePiece, Pages(p => p with { Texte = p.Texte.Replace("Exercice clos le 30/06/2024", "Exercice N 31/12/2024 Exercice N-1 31/12/2023") }));
        Exiger(r is { Verdict: Verdict.Conforme, Preuve.DeTrouve.Page: 1 }, $"jumeau : la clôture déposée lue (colonne N) : conforme (rendu : {r.Verdict}, {r.Raison})");
        // Les pages illisibles seules : je ne sais pas.
        r = await ControleAsync(d, ReglesDca.DatePiece, Pages(p => p with { Texte = "", Illisible = "page sans texte (scan ?)" }));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("aucune date de clôture lue"), $"pages sans texte : je ne sais pas, jamais conforme (rendu : {r.Verdict}, {r.Raison})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LOT 11 : FORME JURIDIQUE, DECLARATION DE CONFIDENTIALITE, COMPTE DE RESULTAT PUBLIE (dca-1.4.0)
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Les bords des quatre regles du lot 11, sur les dossiers 1 (tout conforme) et 13 (tout non conforme) : chaque refus a son
    /// jumeau accepte, et ce qui n'est pas sur (reconnaissance de texte, texte partiel, mention d'une autre societe) rend « Je ne sais pas »
    /// ou rien, jamais un Non conforme.</summary>
    private static async Task FormeEtDeclarationAsync(string racine)
    {
        Console.WriteLine("=== forme juridique, déclaration de confidentialité, compte de résultat publié (lot 11)");
        foreach (var (ecrite, famille) in new (string, string?)[]
                 {
                     ("SAS", "SAS"), ("S.A.S.U.", "SAS"), ("Société par actions simplifiée unipersonnelle", "SAS"), ("SARL", "SARL"), ("EURL", "SARL"),
                     ("Entreprise unipersonnelle à responsabilité limitée", "SARL"), ("SELARL", "SELARL"), ("Société anonyme", "SA"), ("S.A.", "SA"),
                     ("Société civile immobilière", "SCI"), ("Société en nom collectif", "SNC"), ("Association", null),
                 })
            Exiger(ReglesDca.FamilleDe(ecrite) == famille, $"forme « {ecrite} » : {famille ?? "non reconnue"} (lu : {ReglesDca.FamilleDe(ecrite) ?? "non reconnue"})");
        Exiger(ReglesDca.Compatibles("SELARL", "SARL") && ReglesDca.Compatibles("SAS", "SAS") && !ReglesDca.Compatibles("SA", "SAS") && !ReglesDca.Compatibles("SARL", "SAS"),
               "familles voisines : SELARL et SARL oui, SA et SAS non, SARL et SAS non");

        var d1 = DossierEssai(racine, "1-conforme");
        var p1 = PiecesEssai(racine, "1-conforme");
        var d13 = DossierEssai(racine, "13-forme-categorie-article-resultat-publie");
        var p13 = PiecesEssai(racine, "13-forme-categorie-article-resultat-publie");
        static PiecesDuFlux Texte(PiecesDuFlux p, string fichier, Func<string, string> f)
            => p with { Pieces = [.. p.Pieces.Select(x => x.Fichier != fichier ? x : x with { Pages = [.. x.Pages.Select(pg => pg with { Texte = f(pg.Texte) })] })] };
        static PiecesDuFlux Ocr(PiecesDuFlux p) => p with { Pieces = [.. p.Pieces.Select(x => x with { Pages = [.. x.Pages.Select(pg => pg with { Reconnaissance = "lue par reconnaissance de texte (confiance 74 %)" })] })] };
        var bilan13 = p13.Pieces[0].Fichier;
        var decl1 = p1.Pieces[1].Fichier;
        var decl13 = p13.Pieces[1].Fichier;

        // coherence_forme_juridique
        var r = await ControleAsync(d13, ReglesDca.FormeJuridique, Texte(p13, bilan13, t => t.Replace("BOULANGERIE DES ESSAIS\nSARL au capital", "Cabinet EXPERTISE DU TEST\nSARL au capital")));
        Exiger(r.Verdict == Verdict.SansObjet, $"forme : « SARL au capital » sous le nom d'un AUTRE (le cabinet comptable) : ne compte pas, sans objet (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13, ReglesDca.FormeJuridique, Texte(p13, bilan13, t => t.Replace("BOULANGERIE DES ESSAIS\nSARL au capital", "BOULANGERIE DES ESSAIS\nreprésentée par HOLDING DU TEST, SARL au capital")));
        Exiger(r.Verdict == Verdict.SansObjet, $"forme : un associé « HOLDING DU TEST, SARL au capital » sous le nom : ne compte pas (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13, ReglesDca.FormeJuridique, Texte(p13, bilan13, t => t.Replace("SARL au capital", "SAS au capital")));
        Exiger(r is { Verdict: Verdict.Conforme, Preuve.DeTrouve.Page: 1 }, $"forme : jumeau, « SAS au capital » sous le nom d'une SAS : conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13, ReglesDca.FormeJuridique, Texte(p13, bilan13, t => t.Replace("BOULANGERIE DES ESSAIS\nSARL au capital de 10 000 euros", "Notre société et sa filiale, la BOULANGERIE DES ESSAIS")));
        Exiger(r.Verdict == Verdict.SansObjet, $"forme : « sa » minuscule n'est pas une forme, et sans « au capital » rien n'est lu (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13, ReglesDca.FormeJuridique, Ocr(p13));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("reconnaissance de texte"), $"forme : SARL lue par reconnaissance de texte : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        // Forme du registre inconnue (dossier de la copie de dev sans v2.INSCRIT_PM) : rien imprime, sans objet ; une forme imprimee, je ne sais pas.
        var sansForme = d13 with { Dossier = d13.Dossier! with { Forme = "", CodeForme = "" } };
        r = await ControleAsync(sansForme, ReglesDca.FormeJuridique, Texte(p13, bilan13, t => t.Replace("SARL au capital de 10 000 euros\n", "")));
        Exiger(r.Verdict == Verdict.SansObjet, $"forme du registre inconnue et aucune forme imprimée : sans objet (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(sansForme, ReglesDca.FormeJuridique, p13);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("registre n'est pas reconnue"), $"forme du registre inconnue, SARL imprimée : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");

        // coherence_type_entreprise
        r = await ControleAsync(d1, ReglesDca.TypeEntreprise, Texte(p1, decl1, t => t.Replace("des petites entreprises", "des petites entreprises, et non des micro-entreprises,")));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("plusieurs catégories"), $"catégorie : deux catégories nommées : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d1, ReglesDca.TypeEntreprise, Texte(p1, decl1, t => t.Replace(", répond à la définition des petites entreprises au sens de l'article L.123-16 du code de commerce", "")));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("ne nomme pas"), $"catégorie : aucune nommée : je ne sais pas, jamais conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13, ReglesDca.TypeEntreprise, Ocr(p13));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("reconnaissance de texte"), $"catégorie : autre catégorie lue par reconnaissance de texte : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13, ReglesDca.TypeEntreprise, Texte(p13, decl13, t => t.Replace("micro-entreprises", "petites entreprises")));
        Exiger(r.Verdict == Verdict.Conforme, $"catégorie : jumeau, « petites entreprises » au niveau 2 : conforme (rendu : {r.Verdict}, {r.Raison})");

        // presence_articles_legaux
        foreach (var article in new[] { "L 232-25", "L232-25", "L. 232 - 25" })
        {
            r = await ControleAsync(d13, ReglesDca.ArticlesLegaux, Texte(p13, decl13, t => t.Replace("ne sera pas rendu public.", $"ne sera pas rendu public (article {article} du code de commerce).")));
            Exiger(r.Verdict == Verdict.Conforme, $"article : « {article} » lu : conforme (rendu : {r.Verdict}, {r.Raison})");
        }
        // L'article coupe en fin de ligne (declaration du flux 88977 de RIG_DEV, validee : bloquee a tort par la mesure dca-1.4.0 lue ligne a ligne).
        r = await ControleAsync(d13, ReglesDca.ArticlesLegaux, Texte(p13, decl13, t => t.Replace("ne sera pas rendu public.",
            "ne sera pas rendu public en application de l'article L. 232-\n25 du code de commerce et du premier alinéa de l'article L. 524-6-6 du code rural.")));
        Exiger(r is { Verdict: Verdict.Conforme, Preuve.DeTrouve.Phrase: { } citee } && citee.Contains("232- 25", StringComparison.Ordinal),
               $"article coupé en fin de ligne (« L. 232- » / « 25 du code ») : lu sur les deux lignes jointes, conforme (rendu : {r.Verdict}, {r.Raison} -- {r.Preuve?.DeTrouve.Phrase})");
        r = await ControleAsync(d13, ReglesDca.ArticlesLegaux, Texte(p13, decl13, t => t.Replace("ne sera pas rendu public.", "ne sera pas rendu public (article L. 232-\n26 du code).")));
        Exiger(r.Verdict == Verdict.NonConforme, $"jumeau : « L. 232- » / « 26 » n'est pas l'article L.232-25 : non conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13, ReglesDca.ArticlesLegaux, Ocr(p13));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("reconnaissance de texte"), $"article : déclaration lue par reconnaissance de texte, article non lu : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13, ReglesDca.ArticlesLegaux, Texte(p13, decl13, _ => "DÉCLARATION DE CONFIDENTIALITÉ DU COMPTE DE RÉSULTAT"));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("texte partiel"), $"article : seul le titre est lu (corps en image) : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");

        // presence_donnees_chiffrees_compte_resultat
        r = await ControleAsync(d13, ReglesDca.ResultatPublie, Texte(p13, bilan13, t => t.Replace("COMPTE DE RÉSULTAT DE L'EXERCICE clos le 31/12/2024\n", "INFORMATIONS SUR LE COMPTE DE RÉSULTAT\n")));
        Exiger(r.Verdict == Verdict.Conforme, $"compte de résultat publié : une annexe chiffrée sans titre de compte de résultat ne compte pas : conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13, ReglesDca.ResultatPublie, Texte(p13, bilan13, t => t.Replace("Résultat d'exploitation 70 000\nImpôts sur les bénéfices 12 000\nBénéfice ou perte 45 230", "")));
        Exiger(r.Verdict == Verdict.Conforme, $"compte de résultat publié : trois postes chiffrés seulement (moins de quatre) : conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13, ReglesDca.ResultatPublie, Ocr(p13));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("reconnaissance de texte"), $"compte de résultat publié lu par reconnaissance de texte : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        var p232 = p13 with { Pieces = [p13.Pieces[0] with { Fichier = "PJ_232-500000001-bilan_compte_de_resultat_et_annexes.pdf" }, .. p13.Pieces.Skip(2)] };
        r = await ControleAsync(d13, ReglesDca.ResultatPublie, p232);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("aucune pièce publiée"), $"compte de résultat dans un PJ_232 (bilan, compte de résultat et annexes), sans déclaration : pas jugé publié, je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13 with { Inpi = d13.Inpi with { NiveauConfidentialite = 1, BilanConfidentiel = true, ResultatConfidentiel = false } }, ReglesDca.ResultatPublie, p13);
        Exiger(r.Verdict == Verdict.Conforme, $"niveau 1 (comptes confidentiels) : le bilan n'est pas publié, seule la déclaration compte : conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await ControleAsync(d13 with { Inpi = d13.Inpi with { NiveauConfidentialite = 0, ResultatConfidentiel = false } }, ReglesDca.ResultatPublie, p13);
        Exiger(r.Verdict == Verdict.SansObjet, $"niveau 0 : le compte de résultat est public, sans objet (rendu : {r.Verdict}, {r.Raison})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LOT 20 : LE TEXTE RECOUVERT PAR UNE ANNOTATION N'EST JAMAIS UNE PREUVE (dca-2.0.0 ; relecture finale du plan, objection 2)
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Une page dont du texte est RECOUVERT par une annotation (PagePiece.Recouvert : la couche texte lue garde l'ancien texte, la page
    /// montre la correction -- flux 88973 de RIG_DEV) ne fait trancher AUCUNE regle. (1) Partout : sur quatre dossiers d'essai, chaque
    /// controle qui tranche en citant une page (Conforme, Non conforme, Sans objet -- presences, date imprimee, forme, lectures par le
    /// code...) rend « Je ne sais pas », sans motif, la raison le dit, des que toutes les pages sont recouvertes (MoteurAnalyse.GarderRecouvert) ;
    /// le jumeau sans annotation tranche. (2) Les regles qui lisent le texte de plusieurs pages (ReglesDca.SansRecouvert) ne tranchent pas
    /// non plus quand la page recouverte n'est PAS celle qu'elles citent, ni sur l'absence d'une mention : la date imprimee du bilan
    /// (conforme et non conforme), la forme juridique (non conforme et sans objet), la categorie et l'article de la declaration, le compte de
    /// resultat publie, le type de la declaration (coherence_niveau_confidentialite) -- chacun avec son jumeau non recouvert.
    /// </summary>
    private static async Task TexteRecouvertAsync(string racine)
    {
        Console.WriteLine("=== texte recouvert par une annotation : aucune règle ne tranche dessus (lot 20)");
        const string Annotation = "« 31/12/2023 » sous 2 annotation(s) (Square, FreeText) qui écrivent « 31/12/2024 »";
        static PiecesDuFlux Recouvrir(PiecesDuFlux p, Func<PieceFlux, PagePiece, bool> ou)
            => p with { Pieces = [.. p.Pieces.Select(x => x with { Pages = [.. x.Pages.Select(pg => ou(x, pg) ? pg with { Recouvert = Annotation } : pg)] })] };
        static async Task<IReadOnlyList<ResultatControle>> Analyser(DossierDca d, PiecesDuFlux p)
            => (await new MoteurAnalyse(new LecteurPiecesEssai(p), null, QuestionsDca.Controles).AnalyserAsync(d, CancellationToken.None)).Resultats;
        static bool CiteUnePage(ResultatControle r) => r.Preuve is { } x && (x.DeTrouve.Piece is not null || x.DAttendu.Piece is not null);
        static bool Tranche(ResultatControle r) => r.Verdict is Verdict.Conforme or Verdict.NonConforme or Verdict.SansObjet;
        static string Rendu(ResultatControle r) => $"{r.Verdict}, {r.Raison}";
        static bool DitRecouvert(ResultatControle r) => r is { Verdict: Verdict.JeNeSaisPas, MotifReclamation: null } && r.Raison.Contains("recouvert par une annotation", StringComparison.Ordinal);

        // (1) Partout : toutes les pages recouvertes.
        foreach (var cas in new[] { "1-conforme", "2-a-reclamer", "11-frais-dus-siege-ailleurs-date-fausse", "13-forme-categorie-article-resultat-publie" })
        {
            var d = DossierEssai(racine, cas);
            var p = PiecesEssai(racine, cas);
            var nets = await Analyser(d, p);
            var citant = nets.Where(r => Tranche(r) && CiteUnePage(r)).ToList();
            Exiger(citant.Count >= 3, $"{cas} : jumeau sans annotation, des contrôles tranchent en citant une page ({string.Join(", ", citant.Select(r => r.Id))})");
            var recouverts = await Analyser(d, Recouvrir(p, (_, _) => true));
            var encore = recouverts.Where(r => Tranche(r) && CiteUnePage(r)).Select(r => $"{r.Id} ({r.Verdict})").ToList();
            Exiger(encore.Count == 0, $"{cas}, toutes les pages recouvertes : aucun contrôle ne tranche en citant une page (tranchent encore : {string.Join(", ", encore)})");
            foreach (var r in citant)
                Exiger(DitRecouvert(recouverts.Single(x => x.Id == r.Id)), $"{cas}, {r.Id} ({r.Verdict} sans annotation) : page recouverte = « je ne sais pas » sans motif, raison dite (rendu : {Rendu(recouverts.Single(x => x.Id == r.Id))})");
        }

        // (2) Les regles qui lisent plusieurs pages : la page recouverte n'est pas celle qui est citee.
        var d1 = DossierEssai(racine, "1-conforme");
        var p1 = PiecesEssai(racine, "1-conforme");
        var d11 = DossierEssai(racine, "11-frais-dus-siege-ailleurs-date-fausse");
        var p11 = PiecesEssai(racine, "11-frais-dus-siege-ailleurs-date-fausse");
        var d13 = DossierEssai(racine, "13-forme-categorie-article-resultat-publie");
        var p13 = PiecesEssai(racine, "13-forme-categorie-article-resultat-publie");
        var bilan1 = p1.Pieces[0].Fichier;
        var decl1 = p1.Pieces[1].Fichier;
        var pv1 = p1.Pieces[3].Fichier;
        var decl13 = p13.Pieces[1].Fichier;
        var pv13 = p13.Pieces[3].Fichier;

        async Task Paire(DossierDca d, PiecesDuFlux p, string id, Verdict sans, Func<PieceFlux, PagePiece, bool> ou, string quoi)
        {
            var net = (await Analyser(d, p)).Single(r => r.Id == id);
            Exiger(net.Verdict == sans, $"{id}, {quoi} : jumeau sans annotation, {sans} (rendu : {Rendu(net)})");
            var rec = (await Analyser(d, Recouvrir(p, ou))).Single(r => r.Id == id);
            Exiger(DitRecouvert(rec), $"{id}, {quoi} : du texte recouvert ailleurs que sur la page citée = « je ne sais pas » (rendu : {Rendu(rec)})");
        }
        // La date imprimee du bilan (la regle que le lot 19 laissait passer) : conforme page 1, page 2 du bilan recouverte ; non conforme page 1,
        // page 3 des comptes recouverte.
        await Paire(d1, p1, ReglesDca.DatePiece, Verdict.Conforme, (x, pg) => x.Fichier == bilan1 && pg.Numero == 2, "date lue page 1, page 2 du bilan recouverte");
        await Paire(d11, p11, ReglesDca.DatePiece, Verdict.NonConforme, (x, pg) => pg.Numero == 3, "date fausse lue page 1, page 3 des comptes recouverte");
        var date = (await Analyser(d1, Recouvrir(p1, (x, pg) => x.Fichier == bilan1 && pg.Numero == 1))).Single(r => r.Id == ReglesDca.DatePiece);
        Exiger(DitRecouvert(date) && date.Raison.Contains($"sur la page 1 de « {bilan1} »", StringComparison.Ordinal),
               $"date imprimée lue sur la page recouverte elle-même : « je ne sais pas », la page nommée (rendu : {Rendu(date)})");
        // La forme juridique lit toutes les pieces : non conforme (bilan) et sans objet (aucune mention) ne tiennent pas sur un PV recouvert.
        await Paire(d13, p13, ReglesDca.FormeJuridique, Verdict.NonConforme, (x, _) => x.Fichier == pv13, "SARL lue sur le bilan, procès-verbal recouvert");
        await Paire(d11, p11, ReglesDca.FormeJuridique, Verdict.SansObjet, (_, pg) => pg.Numero == 5, "aucune forme imprimée, page 5 recouverte");
        await Paire(d1, p1, ReglesDca.FormeJuridique, Verdict.Conforme, (x, _) => x.Fichier == pv1, "forme du registre lue, procès-verbal recouvert");
        // La declaration de confidentialite : categorie, article, type (niveau), et le compte de resultat dans les pieces publiees.
        await Paire(d1, p1, ReglesDca.TypeEntreprise, Verdict.Conforme, (x, _) => x.Fichier == decl1, "catégorie nommée, déclaration recouverte");
        await Paire(d13, p13, ReglesDca.TypeEntreprise, Verdict.NonConforme, (x, _) => x.Fichier == decl13, "autre catégorie nommée, déclaration recouverte");
        await Paire(d1, p1, ReglesDca.ArticlesLegaux, Verdict.Conforme, (x, _) => x.Fichier == decl1, "article cité, déclaration recouverte");
        await Paire(d13, p13, ReglesDca.ArticlesLegaux, Verdict.NonConforme, (x, _) => x.Fichier == decl13, "article absent, déclaration recouverte");
        await Paire(d1, p1, ReglesDca.NiveauConfidentialite, Verdict.Conforme, (x, _) => x.Fichier == decl1, "type de la déclaration lu, déclaration recouverte");
        await Paire(d1, p1, ReglesDca.ResultatPublie, Verdict.Conforme, (x, _) => x.Fichier == decl1, "aucun compte de résultat chiffré, déclaration publiée recouverte");
        await Paire(d13, p13, ReglesDca.ResultatPublie, Verdict.NonConforme, (x, pg) => x.Fichier == p13.Pieces[0].Fichier && pg.Numero == 3, "compte de résultat chiffré sur la page recouverte");
        // Jumeau : une annotation sur une piece que la regle ne lit pas ne change rien (la date ne lit que le bilan et le compte de resultat).
        var ailleurs = (await Analyser(d1, Recouvrir(p1, (x, _) => x.Fichier == decl1))).Single(r => r.Id == ReglesDca.DatePiece);
        Exiger(ailleurs.Verdict == Verdict.Conforme, $"jumeau : déclaration recouverte, la date imprimée du bilan reste conforme (rendu : {Rendu(ailleurs)})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LOT 16 : LE PROCES-VERBAL LU PAR LE CODE (dca-1.6.0)
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Les quatre controles du proces-verbal que le CODE tranche avant la question fermee (LecturesParLeCode.cs), sur les variantes du dossier 1
    /// (cloture 31/12/2024, flux recu le 10/04/2025 ; PV « 4-Procès-verbal AGO.pdf », bilan « 1-Bilan Annuel.pdf » page 2) avec le vrai
    /// catalogue (QuestionsDca) et SANS lecture IA : pour chacun, Conforme (phrase citee retrouvee sur sa page, montants au centime), Non conforme
    /// sur une contradiction claire de la couche texte (resolution rejetee, montant different, PV avant la cloture), et « Je ne sais pas » pour
    /// le reste (formulation inconnue, page scannee, plusieurs montants, ecart d'arrondi, PV d'un autre exercice). Les formes de montant sont
    /// celles relevees sur les PV des depots du banc (RIG_DEV).
    /// </summary>
    private static async Task ProcesVerbalAsync(string racine)
    {
        Console.WriteLine("=== procès-verbal lu par le code (lot 16)");
        const string Pv = "4-Procès-verbal AGO.pdf", Bilan = "1-Bilan Annuel.pdf";
        const string ScanPv = "lue par reconnaissance de texte (confiance 88 %)";
        var d = DossierEssai(racine, "1-conforme");
        var p1 = PiecesEssai(racine, "1-conforme");
        PiecesDuFlux Avec(string? pv = null, string? bilanPassif = null, string? reconnaissance = null)
            => p1 with
            {
                Pieces = [.. p1.Pieces.Select(x => x.Fichier == Pv && pv is not null
                                                   ? x with { Pages = [new PagePiece(1, pv, null, reconnaissance)] }
                                                   : x.Fichier == Bilan && bilanPassif is not null
                                                       ? x with { Pages = [.. x.Pages.Select(pg => pg.Numero == 2 ? pg with { Texte = bilanPassif } : pg)] }
                                                       : x)],
            };
        async Task<ResultatControle> Lu(string id, PiecesDuFlux p)
            => (await new MoteurAnalyse(new LecteurPiecesEssai(p), null, QuestionsDca.Controles).AnalyserAsync(d, CancellationToken.None)).Resultats.Single(x => x.Id == id);
        const string Base = "PROCÈS-VERBAL DE L'ASSEMBLÉE GÉNÉRALE ORDINAIRE DU 28/03/2025\nTroisième résolution : l'assemblée décide d'affecter le bénéfice de l'exercice, soit 45 230 euros, au compte report à nouveau.";

        // --- presence_resolution_approuvee
        var r = await Lu(QuestionsDca.ResolutionApprouvee, p1);
        Exiger(r is { Verdict: Verdict.Conforme, Etage: 1 } && Citee(r, p1) && r.Preuve!.DeTrouve.Phrase!.Contains("Cette résolution est adoptée", StringComparison.Ordinal),
               $"résolution : le vote « Cette résolution est adoptée » suit la phrase d'affectation : conforme par le code, la phrase citée (rendu : {r.Verdict} e{r.Etage}, {r.Raison}, {r.Preuve?.DeTrouve})");
        var pRejet = Avec(Base + " Mise aux voix, cette résolution est rejetée à la majorité.");
        r = await Lu(QuestionsDca.ResolutionApprouvee, pRejet);
        Exiger(r is { Verdict: Verdict.NonConforme, Etage: 1 } && Citee(r, pRejet) && r.Preuve!.DeTrouve.Phrase!.Contains("rejetée", StringComparison.Ordinal)
               && r.MotifReclamation?.Contains("résolution d'affectation du résultat votée", StringComparison.Ordinal) == true,
               $"résolution rejetée (couche texte) : non conforme, la phrase du rejet citée, le motif du catalogue (rendu : {r.Verdict}, {r.Raison}, {r.MotifReclamation})");
        r = await Lu(QuestionsDca.ResolutionApprouvee, Avec(Base + " Mise aux voix, cette résolution est rejetée à la majorité.", reconnaissance: ScanPv));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("reconnaissance de texte") && r.Raison.Contains(MoteurAnalyse.IaNonBranchee),
               $"le même rejet lu par reconnaissance de texte : je ne sais pas, puis la porte IA fermée (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(QuestionsDca.ResolutionApprouvee, Avec(Base + " Cette résolution est adoptée - rejetée / par … voix contre."));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("modèle non rempli"), $"modèle « adoptée - rejetée » non rempli : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(QuestionsDca.ResolutionApprouvee, Avec(Base));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas, Etage: 2 } && r.Raison.StartsWith(LecturesParLeCode.Prefixe, StringComparison.Ordinal) && r.Raison.Contains("formulation inconnue")
               && r.Raison.EndsWith(MoteurAnalyse.IaNonBranchee, StringComparison.Ordinal),
               $"phrase d'affectation sans vote (formulation inconnue) : je ne sais pas, la raison du code puis la porte IA fermée (rendu : {r.Verdict} e{r.Etage}, {r.Raison})");
        const string Au = "PROCÈS-VERBAL DES DÉCISIONS DE L'ASSOCIÉ UNIQUE DU 28/03/2025\nDEUXIÈME DÉCISION L'associé unique décide d'affecter le bénéfice de l'exercice, soit 45 230 euros, en totalité au compte autres réserves.";
        var pAu = Avec(Au);
        r = await Lu(QuestionsDca.ResolutionApprouvee, pAu);
        Exiger(r is { Verdict: Verdict.Conforme } && Citee(r, pAu) && r.Preuve!.DeTrouve.Phrase!.Contains("L'associé unique décide d'affecter", StringComparison.Ordinal),
               $"décisions de l'associé unique : « L'associé unique décide d'affecter » est la décision prise : conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(QuestionsDca.ResolutionApprouvee, Avec("PROPOSITION D'AFFECTATION DU RÉSULTAT SOUMISE À L'ASSEMBLÉE GÉNÉRALE DU 28/03/2025\nL'associé unique décide d'affecter le bénéfice de l'exercice, soit 45 230 euros, en totalité au compte autres réserves."));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("proposition ou de projet"), $"jumeau : la même phrase dans une proposition soumise à l'assemblée : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        var pAutre = Avec("PROCÈS-VERBAL DES DÉCISIONS DE L'ASSOCIÉ UNIQUE\nExercice clos le 31 décembre 2023\nDEUXIÈME DÉCISION L'associé unique décide d'affecter le bénéfice de l'exercice, soit 45 230 euros, en totalité au compte autres réserves.");
        r = await Lu(QuestionsDca.ResolutionApprouvee, pAutre);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("autre exercice"), $"PV qui ne nomme que l'exercice clos le 31/12/2023 (dépôt : 31/12/2024) : jamais conforme (rendu : {r.Verdict}, {r.Raison})");

        // --- presence_affectation_resultat (etage 1)
        r = await Lu(ReglesDca.PresenceAffectation, p1);
        Exiger(r is { Verdict: Verdict.Conforme } && Citee(r, p1) && r.Preuve!.DeTrouve.Phrase!.Contains("décide d'affecter le bénéfice", StringComparison.Ordinal),
               $"affectation : la phrase « décide d'affecter … au compte report à nouveau » citée : conforme (rendu : {r.Verdict}, {r.Preuve?.DeTrouve})");
        r = await Lu(ReglesDca.PresenceAffectation, Avec("PROCÈS-VERBAL DE L'ASSEMBLÉE GÉNÉRALE ORDINAIRE DU 28/03/2025\nPremière résolution : l'assemblée approuve les comptes de l'exercice. Cette résolution est adoptée."));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("aucune phrase n'y affecte le résultat"),
               $"PV reconnu sans phrase d'affectation (le seul titre suffisait avant dca-1.6.0) : je ne sais pas, jamais non conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(ReglesDca.PresenceAffectation, pAutre);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("autre exercice"), $"affectation d'un PV d'un autre exercice : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");

        // --- valeur_bilan_vs_pvag : les deux montants lus par le code
        r = await Lu(ReglesDca.ResultatBilanPv, p1);
        Exiger(r is { Verdict: Verdict.Conforme, Etage: 1, Preuve: { Trouve: "45 230 €", Attendu: "45 230 €" } } && Citee(r, p1)
               && r.Preuve.DeTrouve.Piece == Pv && r.Preuve.DAttendu is { Piece: Bilan, Page: 2 },
               $"résultat : 45 230 € au PV et sur le bilan (page 2), au centime : conforme par le code, les deux phrases citées (rendu : {r.Verdict} e{r.Etage}, {r.Raison}, {r.Preuve?.DeTrouve} / {r.Preuve?.DAttendu})");
        const string DeuxColonnes = "BILAN - PASSIF au 31/12/2024\nCapital social ou individuel 10 000\nRésultat de l'exercice (bénéfice ou perte) 45 230 38 100\nTOTAL GENERAL 850 000";
        var pDiff = Avec(Base.Replace("45 230", "52 000"), DeuxColonnes);
        r = await Lu(ReglesDca.ResultatBilanPv, pDiff);
        Exiger(r is { Verdict: Verdict.NonConforme, Etage: 1, Preuve.Trouve: "52 000 €" } && Citee(r, pDiff)
               && r.MotifReclamation == "Le résultat affecté par l'assemblée (52 000 €) n'est pas le résultat de l'exercice inscrit au bilan (45 230 €).",
               $"montant différent (PV 52 000 €, bilan 45 230 € puis 38 100 € de l'exercice précédent) : non conforme, les deux phrases citées et le motif (rendu : {r.Verdict}, {r.Raison}, {r.MotifReclamation})");
        r = await Lu(ReglesDca.ResultatBilanPv, Avec(Base.Replace("45 230", "52 000"), DeuxColonnes, ScanPv));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("reconnaissance de texte"), $"le même écart lu par reconnaissance de texte : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(ReglesDca.ResultatBilanPv, Avec(Base.Replace("45 230", "52 000")));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("deux colonnes"), $"écart sur une ligne du bilan à une seule colonne : la colonne de l'exercice n'est pas sûre, je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(ReglesDca.ResultatBilanPv, Avec(Base.Replace("45 230", "38 100"), DeuxColonnes));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("exercice précédent"), $"montant du PV = colonne de l'exercice précédent : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(ReglesDca.ResultatBilanPv, Avec(Base.Replace("45 230 euros", "45 230,40 euros")));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("au centime, ils ne concordent pas"), $"PV 45 230,40 €, bilan 45 230 € (arrondi) : je ne sais pas, jamais conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(ReglesDca.ResultatBilanPv, Avec(Base + " Le bénéfice de l'exercice 2023 s'élevant à 30 000 euros a été affecté en réserves."));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("plusieurs montants candidats"), $"deux résultats dans le PV : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(ReglesDca.ResultatBilanPv, Avec("PROCÈS-VERBAL DE L'ASSEMBLÉE GÉNÉRALE ORDINAIRE DU 28/03/2025\nL'assemblée décide d'affecter le résultat de l'exercice au compte report à nouveau. Cette résolution est adoptée."));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("aucun montant du résultat lu") && r.Raison.Contains(MoteurAnalyse.IaNonBranchee),
               $"PV sans montant (formulation inconnue) : je ne sais pas, la raison du code puis la porte IA fermée (rendu : {r.Verdict}, {r.Raison})");

        // Les formes de montant relevees sur les PV du banc, lues par le code (valeur signee) ; ce qui n'est pas le resultat n'est pas lu.
        foreach (var (texte, attendu) in new (string, decimal?)[]
                 {
                     ("les comptes font apparaître un bénéfice de VINGT-TROIS MILLE TROIS CENT QUARANTE-SEPT EUROS ET VINGT CENTIMES (23.347,20 €), décident de l'affecter en totalité au compte autres réserves", 23347.20m),
                     ("L'Associée Unique décide d'affecter la perte de l'exercice clos le 31 mars 2026 s'élevant à -11 808 euros de la manière suivante", -11808m),
                     ("Perte de l'exercice : 11 808 euros", -11808m),
                     ("décide d'affecter le résultat déficitaire du deuxième exercice social clos le 30 septembre 2025, d'une somme de MOINS DEUX CENT SOIXANTE-DIX MILLE DIX-SEPT EUROS (- 270 017,00 EUR) au compte report à nouveau", -270017m),
                     ("les résultats de l'exercice, soit un bénéfice s'élevant à la somme de SOIXANTE QUATORZE MILLE VINGT HUIT ¬UROS ET QUATRE VINGT DIX CENTIMES (74 028,90 ¬), comme suit", 74028.90m),
                     ("pour le solde de résultat net, soit 14 089,25 euros, il est décidé de l'affecter en totalité au compte autres réserves", null),
                     ("le résultat de l'exercice en totalité au compte autres réserves (soit 35 118,90 €)", null),
                     ("Le bénéfice distribuable de 55 230 € est affecté aux réserves", null),
                     ("la perte de l'exercice de 1 200 k€ est reportée", null),
                 })
        {
            var lus = LecturesParLeCode.ResultatsDuPv(Avec(texte)).Select(x => x.Valeur).Distinct().ToList();
            Exiger(attendu is null ? lus.Count == 0 : lus is [var v] && v == attendu, $"montant du PV « {texte} » : {attendu?.ToString(CultureInfo.InvariantCulture) ?? "aucun"} (lu : {string.Join(", ", lus)})");
        }
        // Les lectures du premier nombre d'une ligne du bilan (colonne de l'exercice).
        foreach (var (ligne, oui, non) in new (string, decimal, decimal)[]
                 {
                     ("Résultat de l'exercice -11 808 332", -11808m, -11m),
                     ("DI RESULTAT DE L'EXERCICE (bénéfice ou perte) 531 423 491 785", 531423m, 531m),
                     ("7 | Résultat de l'exercice 136 -270 017", -270017m, 136m),
                     ("Résultat de l'exercice (bénéfice ou perte) 10 312 3 536", 10312m, 3536m),
                     ("Résultat de l'exercice (bénéfice ou perte) (19 641) (24 623)", -19641m, 19641m),
                 })
        {
            var p = Avec(bilanPassif: "BILAN - PASSIF au 31/12/2024\n" + ligne);
            var lues = LecturesParLeCode.LignesDuBilan(p).Where(l => l.Texte.Piece.Fichier == Bilan).Select(LecturesParLeCode.PremiersNombres).ToList();
            Exiger(lues is [var l] && l.Contains(oui) && !l.Contains(non), $"ligne « {ligne} » : la colonne de l'exercice peut être {oui}, jamais {non} (lu : {string.Join(" | ", lues.Select(x => string.Join(", ", x)))})");
        }
        r = await Lu(ReglesDca.ResultatBilanPv, Avec(Base.Replace("45 230", "531"), "BILAN - PASSIF au 31/12/2024\nDI RESULTAT DE L'EXERCICE (bénéfice ou perte) 531 423 491 785"));
        Exiger(r.Verdict != Verdict.Conforme, $"PV 531 € contre « 531 423 491 785 » au bilan : jamais conforme (rendu : {r.Verdict}, {r.Raison})");

        // RegleResultat (valeurs citees par la lecture IA, quand le code ne tranche pas) : au centime ; un ecart d'arrondi ou lu sur un scan ne
        // conclut pas. Le PV sans montant laisse la main a la lecture IA simulee.
        var pSansMontant = Avec("PROCÈS-VERBAL DE L'ASSEMBLÉE GÉNÉRALE ORDINAIRE DU 28/03/2025\nL'assemblée décide d'affecter le résultat de l'exercice au compte report à nouveau. Cette résolution est adoptée.");
        async Task<ResultatControle> ParIa(string affecte, PiecesDuFlux p)
        {
            var ia = new IaFixe((q, piece) => q.Id switch
            {
                ReglesDca.ValeurResultatBilan => ReponseIa.Trouvee("45 230", 2, "Résultat de l'exercice (bénéfice ou perte) 45 230", "45230"),
                ReglesDca.ValeurResultatAffectation => ReponseIa.Trouvee(affecte, 1, "l'assemblée décide d'affecter le résultat de l'exercice", affecte),
                _ => ReponseIa.JeNeSaisPas("question hors de ce cas"),
            });
            return (await new MoteurAnalyse(new LecteurPiecesEssai(p), ia, QuestionsDca.Controles).AnalyserAsync(d, CancellationToken.None)).Resultats.Single(x => x.Id == ReglesDca.ResultatBilanPv);
        }
        r = await ParIa("45230", pSansMontant);
        Exiger(r is { Verdict: Verdict.Conforme, Etage: 2 }, $"valeurs citées par la lecture IA, égales au centime : conforme (rendu : {r.Verdict} e{r.Etage}, {r.Raison})");
        r = await ParIa("45230.4", pSansMontant);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("arrondi"), $"valeurs citées à 0,40 € près : je ne sais pas (un euro d'écart passait conforme avant dca-1.6.0) (rendu : {r.Verdict}, {r.Raison})");
        r = await ParIa("52000", pSansMontant);
        Exiger(r is { Verdict: Verdict.NonConforme, Etage: 2 } && r.MotifReclamation is not null, $"valeurs citées différentes, couche texte : non conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await ParIa("52000", pSansMontant with { Pieces = [.. pSansMontant.Pieces.Select(x => x with { Pages = [.. x.Pages.Select(pg => pg with { Reconnaissance = ScanPv })] })] });
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("reconnaissance de texte"), $"les mêmes, lues sur des pages scannées : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");

        // --- verification_date_lieu_signature
        var pFait = Avec(Base + "\nFait à Grenoble, le 28 mars 2025\nLe Président, Jean DUPONT");
        r = await Lu(QuestionsDca.DateLieuSignature, pFait);
        Exiger(r is { Verdict: Verdict.Conforme, Etage: 1, Preuve.Trouve: "fait à Grenoble, le 28/03/2025" } && Citee(r, pFait),
               $"« Fait à Grenoble, le 28 mars 2025 » entre la clôture (31/12/2024) et le flux (10/04/2025) : conforme par le code (rendu : {r.Verdict} e{r.Etage}, {r.Preuve?.Trouve}, {r.Raison})");
        var pAvant = Avec(Base + "\nFait à Grenoble, le 15 décembre 2024");
        r = await Lu(QuestionsDca.DateLieuSignature, pAvant);
        Exiger(r is { Verdict: Verdict.NonConforme, Etage: 1 } && Citee(r, pAvant) && r.Raison.Contains("AVANT la clôture") && r.MotifReclamation is not null,
               $"PV fait le 15/12/2024, avant la clôture : non conforme, la formule citée (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(QuestionsDca.DateLieuSignature, Avec(Base + "\nFait à Grenoble, le 15 décembre 2024", reconnaissance: ScanPv));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("reconnaissance de texte"), $"la même date lue par reconnaissance de texte : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        // Flux 88973 de RIG_DEV (lot 19) : le PV corrige dans un lecteur PDF garde « 2024 » dans sa couche texte, sous un cache et un texte libre « 2025 » ; la page le dit
        // (PagePiece.Recouvert, LecturePdf) -- le code ne tranche plus, ni non conforme ni conforme. Jumeau : la meme page sans recouvrement
        // reste non conforme (pAvant, juste au-dessus).
        PiecesDuFlux Recouverte(PiecesDuFlux p) => p with { Pieces = [.. p.Pieces.Select(x => x.Fichier == Pv ? x with { Pages = [.. x.Pages.Select(pg => pg with { Recouvert = "« 30 septembre 2024 » sous 2 annotation(s) (Square, FreeText) qui écrivent « 30 septembre 2025 »" })] } : x)] };
        r = await Lu(QuestionsDca.DateLieuSignature, Recouverte(pAvant));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.StartsWith(LecturesParLeCode.Prefixe, StringComparison.Ordinal) && r.Raison.Contains("recouvert par une annotation")
               && r.Raison.Contains("AVANT la clôture"),
               $"PV « fait le 15/12/2024 » sur une page au texte recouvert (flux 88973) : je ne sais pas, la raison nomme le recouvrement et ce qui est lu (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(QuestionsDca.DateLieuSignature, Recouverte(pFait));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("recouvert par une annotation"),
               $"PV « fait le 28/03/2025 » sur une page au texte recouvert : je ne sais pas non plus, jamais conforme sur un texte peut-être caché (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(QuestionsDca.DateLieuSignature, Avec(Base + "\nFait à Grenoble, le 20 avril 2025"));
        Exiger(r is { Verdict: Verdict.NonConforme } && r.Raison.Contains("APRÈS la réception du flux"), $"PV fait après la réception du flux : non conforme (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(QuestionsDca.DateLieuSignature, Avec(Base + "\nFait à Grenoble, le 28 mars 2025\nFait à Lyon, le 15 décembre 2024"));
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("plusieurs dates"), $"deux formules qui se contredisent : je ne sais pas (rendu : {r.Verdict}, {r.Raison})");
        r = await Lu(QuestionsDca.DateLieuSignature, p1);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas } && r.Raison.Contains("aucune formule « Fait à") && r.Raison.Contains(MoteurAnalyse.IaNonBranchee),
               $"date seulement dans l'en-tête, sans « Fait à … » (formulation inconnue) : je ne sais pas, puis la porte IA fermée (rendu : {r.Verdict}, {r.Raison})");
    }

    /// <summary>Chaque phrase citee d'un verdict tranche est sur sa page (aux blancs pres) : 0 « Conforme » sans citation retrouvee.</summary>
    private static bool Citee(ResultatControle r, PiecesDuFlux p)
        => r.Preuve is { } preuve && new[] { preuve.DeTrouve, preuve.DAttendu }.Where(s => s.Piece is not null)
               .All(s => p.Pieces.FirstOrDefault(x => x.Fichier == s.Piece)?.Pages.FirstOrDefault(x => x.Numero == s.Page) is { } page
                         && Espaces(page.Texte).Contains(Espaces(s.Phrase!), StringComparison.Ordinal))
           && r.Preuve.DeTrouve.Piece is not null;

    // ------------------------------------------------------------------------------------------------------------------------------
    // LOT 17 : SIGNATAIRE, QUALITE, ASSOCIE UNIQUE, CAPITAL ET TAILLE LUS PAR LE CODE (dca-1.7.0)
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Les controles de lecture que le CODE tranche depuis dca-1.7.0 (LecturesParLeCode.cs), sur les variantes du dossier 1 (cloture
    /// 31/12/2024, petite entreprise, 12 salaries ; PV « 4-Procès-verbal AGO.pdf », passif « 1-Bilan Annuel.pdf » page 2, declaration « 2-… »,
    /// compte de resultat « 3-… ») avec le vrai catalogue et SANS lecture IA. Pour chacun : Conforme seulement sur une egalite exacte (nom ecrit
    /// mot a mot, montant au centime, chaque montant sous le seuil) avec la phrase citee retrouvee sur sa page ; Non conforme sur une
    /// contradiction nette de la couche texte, sans motif de reclamation (a revoir) ; « Je ne sais pas » pour le reste -- et chaque refus a son
    /// jumeau. Les formes sont celles relevees sur les 147 depots du banc (RIG_DEV, 2026-12-19).
    /// </summary>
    private static async Task SignatairesCapitalTailleAsync(string racine)
    {
        Console.WriteLine("=== signataire, qualité, associé unique, capital et taille lus par le code (lot 17)");
        const string Pv = "4-Procès-verbal AGO.pdf", Bilan = "1-Bilan Annuel.pdf", Decla = "2-Déclaration de confidentialité.pdf", Cr = "3-Compte de résultat.pdf";
        const string Scan = "lue par reconnaissance de texte (confiance 88 %)";
        var p1 = PiecesEssai(racine, "1-conforme");
        // Le registre tel que DossierDca.LireAsync le lit : nom de famille et prenoms separes, la denomination d'une personne morale.
        DirigeantDca Pp(string famille, string prenoms, string fonction) => new() { Nom = $"{famille} {prenoms}", Fonction = fonction, NomDeFamille = famille, Prenoms = prenoms };
        var d1 = DossierEssai(racine, "1-conforme");
        var d = d1 with { Dirigeants = [Pp("DUPONT", "Jean Pierre", "président")] };
        DossierDca Avec(params DirigeantDca[] dirigeants) => d with { Dirigeants = dirigeants };
        PiecesDuFlux Page(PiecesDuFlux p, string fichier, int page, string texte, string? reconnaissance = null)
            => p with { Pieces = [.. p.Pieces.Select(x => x.Fichier != fichier ? x : x with { Pages = [.. x.Pages.Select(pg => pg.Numero != page ? pg : pg with { Texte = texte, Reconnaissance = reconnaissance })] })] };
        const string Corps = "PROCÈS-VERBAL DE L'ASSEMBLÉE GÉNÉRALE ORDINAIRE DU 28/03/2025\nTroisième résolution : l'assemblée décide d'affecter le bénéfice de l'exercice, soit 45 230 euros, au compte report à nouveau. Cette résolution est adoptée à l'unanimité.\n";
        PiecesDuFlux Pvs(string signature, string? reconnaissance = null) => Page(p1, Pv, 1, Corps + signature, reconnaissance);
        async Task<ResultatControle> Lu(string id, DossierDca dossier, PiecesDuFlux p, ILecteurIa? ia = null)
            => (await new MoteurAnalyse(new LecteurPiecesEssai(p), ia, QuestionsDca.Controles).AnalyserAsync(dossier, CancellationToken.None)).Resultats.Single(x => x.Id == id);
        string Vu(ResultatControle r) => $"{r.Verdict} e{r.Etage}, {r.Raison}, « {r.Preuve?.Trouve} »";
        bool Inconnu(ResultatControle r, string raison) => r.Verdict == Verdict.JeNeSaisPas && r.Raison.Contains(raison, StringComparison.Ordinal);

        // --- verification_signataire_kbis : le nom sous la formule finale, mot a mot
        var p = Pvs("Certifié conforme\nLe Président\nMonsieur Jean DUPONT");
        var r = await Lu(QuestionsDca.Signataire, d, p);
        Exiger(r is { Verdict: Verdict.Conforme, Etage: 1, MotifReclamation: null } && Citee(r, p) && r.Preuve!.Trouve.Contains("Monsieur Jean DUPONT", StringComparison.Ordinal),
               $"signataire « Monsieur Jean DUPONT » sous « Certifié conforme », DUPONT Jean Pierre au registre : conforme par le code, la phrase citée (rendu : {Vu(r)})");
        foreach (var (signature, pourquoi) in new[]
                 {
                     ("Monsieur J. DUPONT", "une initiale"), ("Monsieur Paul Jean DUPONT", "un prénom de plus"), ("Monsieur DUPONT", "le nom de famille seul"),
                     ("Monsieur Jean DUPONT Docusign Envelope ID: 2B3EC909", "un mot collé sur la même ligne"),
                 })
        {
            r = await Lu(QuestionsDca.Signataire, d, Pvs($"Certifié conforme\nLe Président\n{signature}"));
            Exiger(Inconnu(r, "mot à mot") && r.Raison.EndsWith(MoteurAnalyse.IaNonBranchee, StringComparison.Ordinal),
                   $"signataire « {signature} » ({pourquoi}) : jamais conforme, je ne sais pas puis la porte IA fermée (rendu : {Vu(r)})");
        }
        p = Pvs("Certifié conforme\nLe Président\nMonsieur Jean DUPONT\nDocusign Envelope ID: 2B3EC909");
        r = await Lu(QuestionsDca.Signataire, d, p);
        Exiger(r is { Verdict: Verdict.Conforme } && Citee(r, p), $"jumeau : le même mot à la ligne suivante n'est pas du nom : conforme (rendu : {Vu(r)})");
        p = Pvs("Certifié conforme\nLe Président\nMonsieur Jean\nDUPONT");
        r = await Lu(QuestionsDca.Signataire, d, p);
        Exiger(r is { Verdict: Verdict.Conforme } && Citee(r, p), $"le nom inscrit coupé en fin de ligne (« Jean⏎DUPONT ») : conforme (rendu : {Vu(r)})");
        r = await Lu(QuestionsDca.Signataire, d, Pvs("Certifié conforme\nPour la société DUPONT JEAN"));
        Exiger(Inconnu(r, "mot à mot"), $"« la société DUPONT JEAN » est une dénomination, pas le dirigeant : je ne sais pas (rendu : {Vu(r)})");
        // Un autre nom, avec une qualite de dirigeant : non conforme (a revoir), sur la seule couche texte ; « Le Président » peut etre le
        // president de seance ; un prenom commun (nom d'usage ?) ou une personne morale au registre : on ne sait pas.
        var gerant = Avec(Pp("DUPONT", "Jean Pierre", "gérant"));
        p = Pvs("Certifié conforme\nLe Gérant\nMonsieur Paul MARTIN");
        r = await Lu(QuestionsDca.Signataire, gerant, p);
        Exiger(r is { Verdict: Verdict.NonConforme, Etage: 1, MotifReclamation: null } && Citee(r, p) && r.Raison.Contains("Paul MARTIN"),
               $"« Le Gérant, Monsieur Paul MARTIN », DUPONT Jean Pierre gérant au registre : non conforme sans motif (à revoir), la phrase citée (rendu : {Vu(r)})");
        foreach (var (dossier, pieces, pourquoi) in new (DossierDca, PiecesDuFlux, string)[]
                 {
                     (gerant, Pvs("Certifié conforme\nLe Gérant\nMonsieur Paul MARTIN", Scan), "lu par reconnaissance de texte"),
                     (gerant, Pvs("Certifié conforme\nLe Président\nMonsieur Paul MARTIN"), "« Le Président » : président de séance ?"),
                     (gerant, Pvs("Certifié conforme\nLe Gérant\nMonsieur Jean MARTIN"), "un prénom du dirigeant inscrit"),
                     (Avec(new DirigeantDca { Nom = "GJ INVEST", Fonction = "président", PersonneMorale = true }), Pvs("Certifié conforme\nLe Gérant\nMonsieur Paul MARTIN"), "une personne morale au registre"),
                     (Avec(Pp("DUPONT", "Jean Pierre", "président"), Pp("MARTIN", "Paul", "commissaire aux comptes titulaire")), Pvs("Certifié conforme\nMonsieur Paul MARTIN"), "un commissaire aux comptes n'est pas un signataire"),
                 })
        {
            r = await Lu(QuestionsDca.Signataire, dossier, pieces);
            Exiger(r.Verdict == Verdict.JeNeSaisPas, $"jumeau ({pourquoi}) : ni conforme ni non conforme, je ne sais pas (rendu : {Vu(r)})");
        }
        p = Pvs("Certifié conforme\nLa Présidente\nLa société GJ INVEST\nReprésentée par Monsieur Thomas GRANGET");
        r = await Lu(QuestionsDca.Signataire, Avec(new DirigeantDca { Nom = "GJ INVEST", Fonction = "président", PersonneMorale = true }), p);
        Exiger(r is { Verdict: Verdict.Conforme } && Citee(r, p) && r.Preuve!.Trouve.Contains("GJ INVEST"), $"personne morale présidente nommée sous la formule finale : conforme (rendu : {Vu(r)})");
        r = await Lu(QuestionsDca.Signataire, d, Page(p1, Pv, 1, "PROCÈS-VERBAL DES DÉCISIONS DE L'ASSOCIÉ UNIQUE\nExercice clos le 31 décembre 2023\nDEUXIÈME DÉCISION L'associé unique décide d'affecter le bénéfice de l'exercice, soit 45 230 euros, en totalité au compte autres réserves.\nCertifié conforme\nLe Président\nMonsieur Jean DUPONT"));
        Exiger(Inconnu(r, "autre exercice"), $"signataire inscrit sous un PV qui ne nomme que l'exercice 2023 (dépôt : 2024) : je ne sais pas (rendu : {Vu(r)})");

        // --- verification_qualite_signataire
        p = Pvs("Certifié conforme\nLe Président\nMonsieur Jean DUPONT");
        r = await Lu(QuestionsDca.QualiteSignataire, d, p);
        Exiger(r is { Verdict: Verdict.Conforme, Etage: 1 } && Citee(r, p) && r.Preuve!.Trouve.StartsWith("président", StringComparison.Ordinal),
               $"« Le Président / Monsieur Jean DUPONT », président au registre : qualité conforme par le code (rendu : {Vu(r)})");
        r = await Lu(QuestionsDca.QualiteSignataire, Avec(Pp("DUPONT", "Jean Pierre", "Président du conseil d'administration")), p);
        Exiger(r.Verdict == Verdict.Conforme, $"« Le Président » et « président du conseil d'administration » au registre : même qualité (rendu : {Vu(r)})");
        r = await Lu(QuestionsDca.QualiteSignataire, gerant, p);
        Exiger(r.Verdict == Verdict.JeNeSaisPas, $"« Le Président » sous un PV, gérant au registre : président de séance, je ne sais pas -- jamais non conforme (rendu : {Vu(r)})");
        p = Pvs("Certifié conforme\nMonsieur Jean DUPONT, Gérant");
        r = await Lu(QuestionsDca.QualiteSignataire, d, p);
        Exiger(r is { Verdict: Verdict.NonConforme, MotifReclamation: null } && Citee(r, p), $"« Monsieur Jean DUPONT, Gérant », président au registre : non conforme sans motif (à revoir) (rendu : {Vu(r)})");
        r = await Lu(QuestionsDca.QualiteSignataire, d, Pvs("Certifié conforme\nMonsieur Jean DUPONT, Gérant", Scan));
        Exiger(r.Verdict == Verdict.JeNeSaisPas, $"la même qualité lue par reconnaissance de texte : je ne sais pas (rendu : {Vu(r)})");
        r = await Lu(QuestionsDca.QualiteSignataire, d, Pvs("Certifié conforme\nMonsieur Jean DUPONT"));
        Exiger(Inconnu(r, "aucune qualité"), $"le nom sans qualité écrite à côté : je ne sais pas (rendu : {Vu(r)})");
        var au = d with { Dossier = d.Dossier! with { AssocieUnique = true } };
        p = Pvs("Certifié conforme\nL'Associé unique\nMonsieur Jean DUPONT");
        r = await Lu(QuestionsDca.QualiteSignataire, au, p);
        Exiger(r is { Verdict: Verdict.Conforme } && Citee(r, p), $"« L'Associé unique / Monsieur Jean DUPONT », société inscrite à associé unique : conforme (rendu : {Vu(r)})");
        r = await Lu(QuestionsDca.QualiteSignataire, d, p);
        Exiger(r.Verdict == Verdict.JeNeSaisPas, $"jumeau : la même signature, société non inscrite à associé unique : je ne sais pas (rendu : {Vu(r)})");

        // --- verification_identite_signataire : la ligne du signataire de la declaration de confidentialite
        const string Declaration = "DÉCLARATION DE CONFIDENTIALITÉ DU COMPTE DE RÉSULTAT\nLa société BOULANGERIE DES ESSAIS, SAS au capital de 10 000 euros, répond à la définition des petites entreprises au sens de l'article L.123-16 du code de commerce.\n";
        p = Page(p1, Decla, 1, Declaration + "Identité et qualité du représentant légal signataire : Monsieur Jean DUPONT, Président\nElle déclare que son compte de résultat ne sera pas rendu public (article L.232-25 du code de commerce).");
        r = await Lu(QuestionsDca.IdentiteSignataireDeclaration, d, p);
        Exiger(r is { Verdict: Verdict.Conforme, Etage: 1 } && Citee(r, p) && r.Preuve!.DeTrouve.Piece == Decla, $"« représentant légal signataire : Monsieur Jean DUPONT » : conforme par le code (rendu : {Vu(r)})");
        p = Page(p1, Decla, 1, Declaration + "Représentée par Monsieur Paul MARTIN, Président\nElle déclare que son compte de résultat ne sera pas rendu public.");
        r = await Lu(QuestionsDca.IdentiteSignataireDeclaration, d, p);
        Exiger(r is { Verdict: Verdict.NonConforme, MotifReclamation: null } && Citee(r, p), $"« Représentée par Monsieur Paul MARTIN, Président » (la déclaration nomme le représentant légal) : non conforme sans motif (rendu : {Vu(r)})");
        r = await Lu(QuestionsDca.IdentiteSignataireDeclaration, Avec(Pp("EPAUD", "Romy Nadège", "gérant")), Page(p1, Decla, 1, Declaration + "Représentée par Madame Romy TURI, gérante\nElle déclare que son compte de résultat ne sera pas rendu public."));
        Exiger(r.Verdict == Verdict.JeNeSaisPas, $"« Madame Romy TURI » pour EPAUD Romy (nom d'usage ?) : je ne sais pas (rendu : {Vu(r)})");
        r = await Lu(QuestionsDca.IdentiteSignataireDeclaration, d, Page(p1, Decla, 1, "DÉCLARATION DE CONFIDENTIALITÉ\nLa société DUPONT JEAN PIERRE, SARL au capital de 10 000 euros, déclare que son compte de résultat ne sera pas rendu public."));
        Exiger(Inconnu(r, "aucune ligne du signataire"), $"le nom du dirigeant dans la dénomination seulement, sans ligne du signataire : je ne sais pas (rendu : {Vu(r)})");

        // --- mention_associe_unique : l'associe unique qui decide
        p = Page(p1, Pv, 1, "DÉCISIONS DE L'ASSOCIÉ UNIQUE DU 28/03/2025\nDEUXIÈME DÉCISION L'associé unique décide d'affecter le bénéfice de l'exercice, soit 45 230 euros, en totalité au compte autres réserves.");
        r = await Lu(QuestionsDca.AssocieUnique, au, p);
        Exiger(r is { Verdict: Verdict.Conforme, Etage: 1 } && Citee(r, p), $"« Décisions de l'associé unique » : conforme par le code (rendu : {Vu(r)})");
        p = Page(p1, Pv, 1, "PROCÈS-VERBAL\nL'actionnaire unique, après avoir entendu la lecture du rapport de gestion, approuve les comptes annuels. Il décide d'affecter le bénéfice de l'exercice, soit 45 230 euros, au compte report à nouveau.");
        r = await Lu(QuestionsDca.AssocieUnique, au, p);
        Exiger(r is { Verdict: Verdict.Conforme } && Citee(r, p), $"« L'actionnaire unique, après avoir…, approuve » : conforme (rendu : {Vu(r)})");
        foreach (var (texte, pourquoi) in new[]
                 {
                     ("BOULANGERIE DES ESSAIS, Société à associé unique\n" + Corps, "la seule forme de la société"),
                     ("CONVOCATION DE L'ASSOCIÉE UNIQUE La Présidente décide de convoquer l'associée unique le 28 mars 2025.\n" + Corps, "une convocation"),
                 })
        {
            r = await Lu(QuestionsDca.AssocieUnique, au, Page(p1, Pv, 1, texte));
            Exiger(Inconnu(r, "ne nomme pas l'associé unique"), $"jumeau ({pourquoi}) : pas une décision de l'associé unique, je ne sais pas -- jamais non conforme (rendu : {Vu(r)})");
        }

        // --- capital_social_bilan_vs_kbis : chaque montant de la ligne du capital, au centime (capital inscrit : 10 000 €)
        PiecesDuFlux Passif(string ligne, string? reconnaissance = null, string titre = "BILAN - PASSIF au 31/12/2024")
            => Page(p1, Bilan, 2, $"{titre}\n{ligne}\nRésultat de l'exercice (bénéfice ou perte) 45 230\nTOTAL GENERAL 850 000", reconnaissance);
        foreach (var ligne in new[]
                 {
                     "Capital social ou individuel 10 000 10 000", "Capital social ou individuel (1) * (Dont versé : 10 000) DA 10 000 10 000",
                     "Capital social ou individuel * 120 10 000 10 000", "(dont versé : 10 000 ) 4,46Capital 10 000 3,43 10 000",
                 })
        {
            p = Passif(ligne);
            r = await Lu(ReglesDca.CapitalSocial, d, p);
            Exiger(r is { Verdict: Verdict.Conforme, Etage: 1, Preuve.Trouve: "10 000 €", Preuve.Attendu: "10 000 €" } && Citee(r, p) && r.Preuve.DeTrouve is { Piece: Bilan, Page: 2 },
                   $"« {ligne} » : chaque montant vaut le capital inscrit, conforme par le code (rendu : {Vu(r)})");
        }
        var capital = (decimal c) => d with { Dossier = d.Dossier! with { Capital = c } };
        r = await Lu(ReglesDca.CapitalSocial, capital(120_000m), Passif("Capital social ou individuel * 120 000 120 000"));
        Exiger(r.Verdict == Verdict.Conforme, $"capital de 120 000 € : « 120 » n'est pas pris pour le code de ligne (rendu : {Vu(r)})");
        foreach (var (dossier, pieces, raison, pourquoi) in new (DossierDca, PiecesDuFlux, string, string)[]
                 {
                     (capital(7_622.45m), Passif("Capital social ou individuel 7 622 7 622"), "au centime", "7 622 € pour 7 622,45 € (bilan arrondi)"),
                     (d, Passif("Capital social ou individuel * 120"), "aucune ligne", "le code de ligne sans montant"),
                     (d, Passif("Capital social ou individuel 50 000"), "colonne de l'exercice", "un seul montant différent"),
                     (d, Passif("Capital social ou individuel 50 000 10 000"), "colonne de l'exercice", "capital changé dans l'année"),
                     (d, Passif("Capital (dont versé) 5 000 10 000 10 000"), "colonne de l'exercice", "un montant versé hors parenthèses"),
                     (d, Passif("Capital social ou individuel 50 000 50 000", Scan), "colonne de l'exercice", "écart lu par reconnaissance de texte"),
                     (d, Passif("Capital social ou individuel 50 50", titre: "BILAN - PASSIF au 31/12/2024 (en milliers d'euros)"), "colonne de l'exercice", "bilan en milliers"),
                     (d, Passif("Capital souscrit non appelé 10 000"), "aucune ligne", "pas la ligne du capital"),
                 })
        {
            r = await Lu(ReglesDca.CapitalSocial, dossier, pieces);
            Exiger(Inconnu(r, raison) && r.Raison.StartsWith(LecturesParLeCode.Prefixe, StringComparison.Ordinal),
                   $"capital : {pourquoi} : je ne sais pas « {raison} » (rendu : {Vu(r)})");
        }
        p = Passif("Capital social ou individuel 50 000 50 000");
        r = await Lu(ReglesDca.CapitalSocial, d, p);
        Exiger(r is { Verdict: Verdict.NonConforme, Etage: 1, MotifReclamation: null, Preuve.Trouve: "50 000 €" } && Citee(r, p),
               $"« Capital social ou individuel 50 000 50 000 », 10 000 € inscrits : non conforme sans motif (à revoir), la ligne citée (rendu : {Vu(r)})");
        r = await Lu(ReglesDca.CapitalSocial, d with { Dossier = d.Dossier! with { CapitalVariable = true } }, p);
        Exiger(r is { Verdict: Verdict.JeNeSaisPas, Etage: 2 } && !r.Raison.Contains(LecturesParLeCode.Prefixe, StringComparison.Ordinal),
               $"capital variable : le code ne lit rien, la règle sur la base décide seule (rendu : {Vu(r)})");
        // RegleCapital (valeur citee par la lecture IA, quand le code ne lit pas la ligne) : au centime depuis dca-1.7.0.
        var sansLigne = Passif("Capitaux propres");
        IaFixe Capital(string valeur) => new((q, _) => q.Id == ReglesDca.ValeurCapital ? ReponseIa.Trouvee(valeur, 2, "Capital social ou individuel", valeur) : ReponseIa.JeNeSaisPas("question hors de ce cas"));
        r = await Lu(ReglesDca.CapitalSocial, d, sansLigne, Capital("10000"));
        Exiger(r is { Verdict: Verdict.Conforme, Etage: 2 }, $"capital cité par la lecture IA, égal au centime : conforme (rendu : {Vu(r)})");
        r = await Lu(ReglesDca.CapitalSocial, d, sansLigne, Capital("10000.5"));
        Exiger(Inconnu(r, "au centime"), $"capital cité à 0,50 € près : je ne sais pas (un euro d'écart passait conforme avant dca-1.7.0) (rendu : {Vu(r)})");
        r = await Lu(ReglesDca.CapitalSocial, d, sansLigne, Capital("50000"));
        Exiger(r is { Verdict: Verdict.NonConforme, Etage: 2 }, $"capital cité différent : non conforme (rendu : {Vu(r)})");

        // --- taille_entreprise : petite entreprise (7,5 M€ de bilan, 15 M€ de chiffre d'affaires, 50 salaries)
        PiecesDuFlux Comptes(string total, string ca, string? reconnaissance = null)
            => Page(Page(p1, Bilan, 2, $"BILAN - PASSIF au 31/12/2024\nCapital social ou individuel 10 000\n{total}"), Cr, 1, $"COMPTE DE RÉSULTAT DE L'EXERCICE\n{ca}\nRésultat de l'exercice 45 230", reconnaissance);
        var sansSalaries = d with { Inpi = d.Inpi with { NbSalaries = null } };
        p = Comptes("TOTAL GENERAL 850 000 1 240 000", "Chiffre d'affaires net 1 200 000 1 100 000");
        r = await Lu(ReglesDca.Taille, sansSalaries, p);
        Exiger(r is { Verdict: Verdict.Conforme, Etage: 1 } && Citee(r, p) && r.Preuve!.Trouve.Contains("total du bilan") && r.Preuve.Trouve.Contains("chiffre d'affaires"),
               $"total du bilan et chiffre d'affaires, chaque montant sous les seuils (salariés inconnus) : conforme par le code (rendu : {Vu(r)})");
        foreach (var (dossier, pieces, raison, pourquoi) in new (DossierDca, PiecesDuFlux, string, string)[]
                 {
                     (sansSalaries, Comptes("TOTAL GENERAL 850 000 1 240 000", "Chiffre d'affaires net 1 200 000 1 100 000", Scan), "reconnaissance de texte", "chiffre d'affaires lu sur une page scannée"),
                     (sansSalaries, Comptes("TOTAL GENERAL 850 000 800 000", "Chiffre d'affaires net 1 200 000 1 100 000"), "dépasse le seuil", "« 850 000 800 000 » lu tel quel (850 000 800 000), jamais découpé"),
                     (sansSalaries, Comptes("TOTAL GENERAL 850 000", "Chiffre d'affaires net 1 200 000 1 100 000"), "une seule colonne", "une seule colonne du total"),
                     (sansSalaries, Comptes("TOTAL GENERAL 850 000 1 240 000", "Chiffres d'affaires nets FJ 1 200 000 FK 300 000"), "FL", "liasse 2052 sans le total"),
                     (d, Comptes("TOTAL GENERAL 8 500 000 8 000 000", "Chiffre d'affaires net 16 000 000 15 500 000"), "dépasse le seuil", "deux seuils dépassés : jamais non conforme par le code"),
                 })
        {
            r = await Lu(ReglesDca.Taille, dossier, pieces);
            Exiger(Inconnu(r, raison) && r.Raison.StartsWith(LecturesParLeCode.Prefixe, StringComparison.Ordinal), $"taille : {pourquoi} : je ne sais pas « {raison} » (rendu : {Vu(r)})");
        }
        p = Comptes("TOTAL GENERAL 8 500 000 8 000 000", "Chiffre d'affaires net 1 200 000 1 100 000");
        r = await Lu(ReglesDca.Taille, d, p);
        Exiger(r is { Verdict: Verdict.Conforme } && Citee(r, p) && r.Preuve!.Trouve.Contains("12 salarié(s)"),
               $"jumeau : total au-dessus du seuil, mais chiffre d'affaires et 12 salariés dessous (deux sur trois) : conforme (rendu : {Vu(r)})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // L'EXEMPLE SUR UN VRAI FLUX (lecture seule de la copie de dev)
    // ------------------------------------------------------------------------------------------------------------------------------

    private sealed record DonneesDev(string Serveur, string BaseV3, string? Source, string? PrepareesLe);

    private static async Task<int> ExempleAsync(int idFlux, string sortie)
    {
        // RIGV3_DONNEES_DEV : un autre jeu (une copie jetable deja migree et importee), pour ne pas jouer une migration sur la base partagee.
        var fichier = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } autre ? autre
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        var dev = JsonSerializer.Deserialize<DonneesDev>(await File.ReadAllTextAsync(fichier), Json)!;
        var connexion = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs())
        {
            DataSource = dev.Serveur, InitialCatalog = dev.BaseV3, ApplicationIntent = ApplicationIntent.ReadOnly, ConnectTimeout = 15,
        }.ConnectionString;
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        var dossier = await DossierDca.LireAsync(cn, idFlux, CancellationToken.None);
        var moteur = new MoteurAnalyse(null, null);
        var analyse = dossier is null ? await moteur.AnalyserAsync(cn, idFlux, CancellationToken.None) : await moteur.AnalyserAsync(dossier, CancellationToken.None);
        var md = Rapport(idFlux, dev, dossier, analyse);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(sortie))!);
        await File.WriteAllTextAsync(sortie, md, new UTF8Encoding(false));
        Console.WriteLine(md);
        return dossier is null ? 2 : 0;
    }

    private static string Cellule(string? s) => string.IsNullOrWhiteSpace(s) ? "—" : s.Replace("|", "\\|", StringComparison.Ordinal).Replace("\r", "").Replace("\n", " ");
    private static string Jour(DateTime? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";
    private static string OuiNon(bool? b) => b is null ? "—" : b.Value ? "oui" : "non";

    private static string Lisible(Verdict v) => v switch
    {
        Verdict.Conforme => "✅ Conforme", Verdict.NonConforme => "❌ Non conforme", Verdict.JeNeSaisPas => "❔ Je ne sais pas", _ => "➖ Sans objet",
    };

    private static string Rapport(int idFlux, DonneesDev dev, DossierDca? d, Analyse a)
    {
        var t = new StringBuilder();
        t.AppendLine($"# Analyse du flux DEMAT_DCA {idFlux} — étage 1 (règles sans IA)");
        t.AppendLine();
        t.AppendLine($"Produit le {DateTime.Now:dd/MM/yyyy à HH:mm} par le banc du lot 1 (`tests\\AnalyseDcaCheck`, commande `AnalyseDcaCheck.exe --exemple {idFlux} <fichier>`),");
        t.AppendLine($"moteur `{a.VersionMoteur}`, sur la copie de dev `{dev.Serveur}` / `{dev.BaseV3}` (copie de {dev.Source ?? "RIG_DEV"} du {dev.PrepareesLe?[..10] ?? "?"}), **en lecture seule**.");
        t.AppendLine("Ni lecteur de pièces (lot 2) ni lecture IA (lot 3) ne sont branchés : les contrôles de pièces et d'étage 2 disent « Je ne sais pas » et pourquoi.");
        t.AppendLine();
        t.AppendLine($"**État : {a.Etat}** · **Synthèse : {a.Synthese?.ToString() ?? "aucune"}**{(a.Raison is { } r ? $" · Raison : {r}" : "")}");
        t.AppendLine();
        var compte = a.Resultats.GroupBy(x => x.Verdict).OrderBy(g => g.Key).Select(g => $"{g.Count()} {Lisible(g.Key)}");
        t.AppendLine($"{a.Resultats.Count} contrôles : {string.Join(" · ", compte)}.");
        t.AppendLine();
        if (d is not null)
        {
            t.AppendLine("## Ce que dit la base");
            t.AppendLine();
            var f = d.Flux;
            t.AppendLine("| | |");
            t.AppendLine("|---|---|");
            t.AppendLine($"| Flux (v2.DEMAT_DCA) | {f.IdFlux}, origine {Cellule(f.Origine)}, émetteur {Cellule(f.Emetteur)}, créé le {Jour(f.DateCreation)} |");
            t.AppendLine($"| Déclaré par le flux | SIREN {Cellule(f.Siren)}, « {Cellule(f.RaisonSociale)} », clôture {Jour(f.DateCloture)}, durée {f.DureeMois?.ToString(CultureInfo.InvariantCulture) ?? "—"} mois, type de compte {Cellule(f.TypeCompte)} |");
            t.AppendLine($"| Confidentialités du flux | bilan {OuiNon(f.Confidentialite)}, résultat {OuiNon(f.ResultatConfidentiel)}, présentation simplifiée {OuiNon(f.PresentationSimplifiee)}, dispense d'annexe {OuiNon(f.DispenseAnnexes)} |");
            t.AppendLine($"| Fichiers déclarés | {Cellule(string.Join(", ", f.Fichiers.Select(x => $"{x.Nom} ({x.Colonne})")))} |");
            var i = d.Inpi;
            t.AppendLine(i.Lu
                ? $"| JSON INPI (DMTDCA_XMLT) | SIREN {Cellule(i.Siren)}, « {Cellule(i.Denomination)} », exercice du {Jour(i.DateDebut)} au {Jour(i.DateCloture ?? i.DateFin)}, niveau de confidentialité {i.NiveauConfidentialite?.ToString(CultureInfo.InvariantCulture) ?? "—"}, {i.NbSalaries?.ToString(CultureInfo.InvariantCulture) ?? "—"} salarié(s), commissaire aux comptes {OuiNon(i.InterventionCac)}, dispense d'annexe {OuiNon(i.DispenseAnnexes)} |"
                : $"| JSON INPI (DMTDCA_XMLT) | non lu : {Cellule(i.Raison)} |");
            t.AppendLine(d.Demande is { } dm ? $"| Demande (v2.DEMANDE) | {dm.Id}, {Cellule(dm.CodeProcessus)}, état {Cellule(dm.Etat)}, « {Cellule(dm.Nom)} » |" : "| Demande | aucune |");
            if (d.Dossier is { } s)
            {
                t.AppendLine($"| Dossier RCS | {Cellule(s.NumeroGestion)} (id {s.Id}), SIREN {Cellule(s.Siren)}, « {Cellule(s.Denomination)} », {Cellule(s.Forme)} ({Cellule(s.CodeForme)}), immatriculé le {Jour(s.DateImmatriculation)} |");
                t.AppendLine($"| Clôture statutaire, fin, radiation | {Cellule(s.ClotureStatutaire)}, fin de la société {(s.SansDuree ? "sans durée" : Jour(s.DateFinSociete))}, radiation {Jour(s.DateRadiation)} |");
                t.AppendLine($"| Capital, activité | {s.Capital?.ToString("#,0.##", CultureInfo.GetCultureInfo("fr-FR")) ?? "—"} {Cellule(s.Monnaie)}{(s.CapitalVariable ? " (variable)" : "")} ; « {Cellule(s.Activite)} », NAF {Cellule(s.CodeNaf)} |");
            }
            else t.AppendLine("| Dossier RCS | introuvable |");
            t.AppendLine($"| Dirigeants | {Cellule(string.Join(" ; ", d.Dirigeants.Select(x => $"{x.Nom} ({x.Fonction})")))} |");
            t.AppendLine($"| Exercices | {Cellule(string.Join(" ; ", d.Exercices.Select(x => $"clos le {Jour(x.DateCloture)}{(x.Depose ? ", déposé" : ", non déposé")}{(x.AutreDepot is { } p ? $" (dépôt {p.Numero} du {Jour(p.Date)})" : "")}")))} |");
            t.AppendLine();
        }
        t.AppendLine("## Contrôle par contrôle");
        t.AppendLine();
        t.AppendLine("| Contrôle | Verdict | Trouvé | Source du trouvé | Attendu | Source de l'attendu | Raison | Motif de réclamation proposé |");
        t.AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (var x in a.Resultats)
            t.AppendLine($"| {Cellule(x.Libelle)} (`{x.Id}`, étage {x.Etage}) | {Lisible(x.Verdict)} | {Cellule(x.Preuve?.Trouve)} | {Cellule(x.Preuve?.DeTrouve.ToString())} | {Cellule(x.Preuve?.Attendu)} | {Cellule(x.Preuve?.DAttendu.ToString())} | {Cellule(x.Raison)} | {Cellule(x.MotifReclamation)} |");
        if (a.TexteReclamation is { } texte)
        {
            t.AppendLine();
            t.AppendLine("## Texte de réclamation proposé");
            t.AppendLine();
            t.AppendLine("```");
            t.Append(texte);
            t.AppendLine("```");
        }
        return t.ToString();
    }
}

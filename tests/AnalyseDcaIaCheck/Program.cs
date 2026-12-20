using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RigV3.Serveur.Socle.AnalyseDepots;

// LE BANC DE LA LECTURE IA DES DCA DEMATERIALISES (lot 3 du plan-d1e0a60a ; cadrage : docs/analyse-dca/cadrage.md).
//
// LecteurIa parle a un FAUX service « chat completions » (FauxService, un HttpMessageHandler) qui COMPTE ses appels et garde ce qu'il a
// recu : aucun service reel, aucune cle reelle, aucune piece reelle. Le banc exige :
//   1. PORTE FERMEE par defaut (configuration vide) et tant que le reglage n'est pas sur : « lecture IA non branchée », ZERO appel ;
//   2. une reponse juste et citee donne un verdict tranche (Conforme, ou Non conforme par le CODE : signataire, date, titre du rapport) ;
//   3. une CITATION INVENTEE donne « Je ne sais pas : citation introuvable page n », jamais Conforme (le test rouge sans GardeCitation) ;
//   4. JSON casse, delai depasse, page hors document, service en erreur : « Je ne sais pas » avec la raison ;
//   5. les montants du bilan et du proces-verbal sont compares par le code (ReglesDca.RegleResultat), la valeur doit se lire dans la citation ;
//   6. la cle vient de la variable d'environnement nommee ; le journal ne recoit ni phrase citee, ni nom, ni texte de page, ni cle ;
//   7. la limite de pages et le delai par dossier ; les controles qui ne s'appliquent pas rendent « Sans objet » sans appel ;
//   8. aucune adresse de service reel ni cle ecrite dans les fichiers du lot.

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

    /// <summary>Une adresse qui ne peut designer aucun service (domaine reserve .invalid, RFC 2606).</summary>
    private static readonly Uri AdresseFactice = new("https://lecture-ia.invalid/v1/chat/completions");

    private static OptionsLecteurIa Ouvertes(int pages = 60, double delaiS = 5, double delaiDossierS = 60, string variableCle = "")
        => new() { Fournisseur = "faux-service-du-banc", Adresse = AdresseFactice, Modele = "modele-du-banc", VariableCle = variableCle,
                   Delai = TimeSpan.FromSeconds(delaiS), DelaiDossier = TimeSpan.FromSeconds(delaiDossierS), PagesMaxParDossier = pages };

    private static async Task<int> Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        await PorteFermeeAsync();
        await ReponseJusteAsync();
        await CitationInventeeAsync();
        await ReponsesCasseesAsync();
        await MontantsParLeCodeAsync();
        await CatalogueAsync();
        await CleEtJournalAsync();
        await LimitesDuDossierAsync();
        Normalisation();
        ContratDeReponse();
        SansAdresseNiCle();

        Console.WriteLine();
        Console.WriteLine(Echecs.Count == 0
            ? $"AnalyseDcaIaCheck : tout est vert ({_ok} vérifications)."
            : $"AnalyseDcaIaCheck : {Echecs.Count} echec(s) sur {_ok + Echecs.Count} vérifications.");
        return Echecs.Count == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LE FAUX SERVICE ET LES PIECES D'ESSAI
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Un service « chat completions » simule : compte les appels, garde les requetes, repond par <see cref="Repondre"/>.</summary>
    private sealed class FauxService : HttpMessageHandler
    {
        public int Appels;
        public readonly List<(string Corps, string? Autorisation)> Recues = [];
        public Func<string, CancellationToken, Task<HttpResponseMessage>> Repondre = (_, _) => Task.FromResult(Chat("""{"je_ne_sais_pas": true, "raison": "question non prévue par le banc"}"""));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            Interlocked.Increment(ref Appels);
            var corps = requete.Content is null ? "" : await requete.Content.ReadAsStringAsync(ct);
            lock (Recues) Recues.Add((corps, requete.Headers.Authorization?.ToString()));
            return await Repondre(corps, ct);
        }

        /// <summary>Une reponse « chat completions » dont le message porte <paramref name="contenu"/>.</summary>
        public static HttpResponseMessage Chat(string contenu)
            => new(HttpStatusCode.OK)
            {
                Content = new StringContent(new JsonObject
                {
                    ["id"] = "banc", ["object"] = "chat.completion",
                    ["choices"] = new JsonArray(new JsonObject { ["index"] = 0, ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = contenu } }),
                }.ToJsonString(), Encoding.UTF8, "application/json"),
            };

        /// <summary>Le texte du message utilisateur d'une requete (la question et les pages).</summary>
        public static string Utilisateur(string corps) => JsonNode.Parse(corps)!["messages"]![1]!["content"]!.GetValue<string>();

        /// <summary>Repond selon la question posee : l'id de la question (catalogue du lot 3 ou valeurs du lot 1) -> le contenu a rendre.</summary>
        public void ParQuestion(Dictionary<string, string> reponses)
        {
            var questions = QuestionsDca.Controles.Select(c => c.Question).Concat(ReglesDca.LecturesValeurs.Select(l => l.Question)).ToList();
            Repondre = (corps, _) =>
            {
                var u = Utilisateur(corps);
                var q = questions.First(x => u.StartsWith("Question : " + x.Texte, StringComparison.Ordinal));
                return Task.FromResult(Chat(reponses.TryGetValue(q.Id, out var r) ? r : """{"je_ne_sais_pas": true, "raison": "non prévu par le banc"}"""));
            };
        }
    }

    /// <summary>Le proces-verbal d'essai : cesure en fin de ligne (« affec-↵ter »), espaces fines dans le montant, apostrophes typographiques.</summary>
    /// <summary>Le proces-verbal d'essai. <paramref name="vote"/> faux : sans la phrase du vote, que le CODE lit avant toute question (lot 16,
    /// LecturesParLeCode) -- la question fermee de presence_resolution_approuvee est alors posee a la lecture IA.</summary>
    private static PieceFlux ProcesVerbal(string signataire = "Jean DUPONT", string montant = "12\u202f345,67", bool vote = true) => new("PV AGO 2025.pdf",
    [
        new PagePiece(1, "PROCÈS-VERBAL DE L’ASSEMBLÉE GÉNÉRALE ORDINAIRE\nL’an deux mille vingt-cinq, le 15 mars 2025, à Grenoble, au siège social, " +
                         "les associés de la société BOULANGERIE DES ESSAIS se sont réunis en assemblée générale ordinaire.\nPREMIÈRE RÉSOLUTION\n" +
                         "L’assemblée générale approuve les comptes de l’exercice clos le 31 décembre 2024 tels qu’ils lui ont été présentés."),
        new PagePiece(2, $"DEUXIÈME RÉSOLUTION\nL’assemblée générale décide d’affec-\nter le bénéfice de l’exercice, soit {montant} euros, en totalité au compte " +
                         $"« report à nouveau ».{(vote ? " Cette résolution est adoptée à l’unanimité." : "")}\nDe tout ce que dessus, il a été dressé le présent procès-verbal.\n" +
                         $"Le Président, {signataire} (signé)"),
    ], [new Reperage(NaturePiece.AffectationResultat, 2, vote ? "Cette résolution est adoptée à l’unanimité." : "DEUXIÈME RÉSOLUTION")]);

    private static PieceFlux Bilan() => new("Bilan 2024.pdf",
    [
        new PagePiece(1, "BILAN ACTIF\nTOTAL GÉNÉRAL 154 321 140 000"),
        new PagePiece(2, "BILAN PASSIF\nCapital social ou individuel 10 000 10 000\nRésultat de l’exercice (bénéfice ou perte) 12 346 9 870\nTOTAL GÉNÉRAL 154 321 140 000"),
    ], [new Reperage(NaturePiece.BilanActif, 1, "BILAN ACTIF"), new Reperage(NaturePiece.BilanPassif, 2, "BILAN PASSIF")]);

    private static PieceFlux RapportCac(string titre) => new("Rapport CAC.pdf",
    [
        new PagePiece(1, $"{titre}\nExercice clos le 31 décembre 2024\nOpinion : nous certifions que les comptes annuels sont réguliers et sincères."),
        new PagePiece(2, "Fait à Lyon, le 2 mars 2025\nLe commissaire aux comptes\nCabinet AUDIT DU BANC, représenté par Marie DURAND"),
    ], [new Reperage(NaturePiece.RapportCommissaireComptes, 1, titre)]);

    private static DossierDca Dossier(bool associeUnique = false, bool cac = false) => new()
    {
        Flux = new FluxDca { IdFlux = 990001, Siren = "123456789", RaisonSociale = "BOULANGERIE DES ESSAIS", DateCloture = new DateTime(2024, 12, 31),
                             DateCreation = new DateTime(2025, 4, 10) },
        Inpi = cac ? new FluxInpi { Lu = true, NiveauConfidentialite = 0, InterventionCac = true } : FluxInpi.Absent("pas de JSON INPI (banc)"),
        Dossier = new DossierRcsDca { Id = 5001, NumeroGestion = "2015B00001", Siren = "123456789", Denomination = "BOULANGERIE DES ESSAIS",
                                      CodeForme = "AS", Forme = "Société par actions simplifiée", AssocieUnique = associeUnique, Capital = 10_000m },
        Dirigeants = [new DirigeantDca { Nom = "DUPONT Jean", Fonction = "Président" }],
    };

    private sealed class Pieces(params PieceFlux[] pieces) : ILecteurPieces
    {
        public Task<PiecesDuFlux> LireAsync(int idFlux, CancellationToken ct) => Task.FromResult(new PiecesDuFlux($@"\\banc\INTEGRATION_BILANS_DEMAT$\{idFlux:0000000000}", pieces));
    }

    private static async Task<Analyse> AnalyserAsync(ILecteurIa ia, DossierDca dossier, params PieceFlux[] pieces)
        => await new MoteurAnalyse(new Pieces(pieces), ia, QuestionsDca.Controles, () => new DateTime(2026, 12, 18, 12, 0, 0)).AnalyserAsync(dossier, CancellationToken.None);

    private static ResultatControle Controle(Analyse a, string id) => a.Resultats.Single(r => r.Id == id);

    private static readonly QuestionIa QResolution = QuestionsDca.Controles.Single(c => c.Id == QuestionsDca.ResolutionApprouvee).Question;

    // ------------------------------------------------------------------------------------------------------------------------------
    // 1. LA PORTE FERMEE
    // ------------------------------------------------------------------------------------------------------------------------------

    private static async Task PorteFermeeAsync()
    {
        Console.WriteLine("=== porte fermée");
        var service = new FauxService();
        var vide = new ConfigurationBuilder().Build();
        var defaut = OptionsLecteurIa.Lire(vide);
        Exiger(defaut.Fournisseur == OptionsLecteurIa.Aucun && defaut.Fermee() == MoteurAnalyse.IaNonBranchee,
               $"configuration vide : fournisseur « aucun », porte fermée (rendu : {defaut.Fournisseur}, {defaut.Fermee()})");
        var ia = new LecteurIa(defaut, transport: service);
        Exiger(!ia.Ouverte, "configuration vide : le lecteur dit sa porte fermée");
        var r = await ia.RepondreAsync(QResolution, ProcesVerbal(), CancellationToken.None);
        Exiger(!r.Sait && r.Raison == MoteurAnalyse.IaNonBranchee, $"porte fermée : « {MoteurAnalyse.IaNonBranchee} » (rendu : {r.Raison})");

        // L'analyse entiere, porte fermee : aucun verdict tranche a l'etage 2, aucun appel.
        var a = await AnalyserAsync(ia, Dossier(associeUnique: true, cac: true), ProcesVerbal(), Bilan(), RapportCac("RAPPORT DU COMMISSAIRE AUX COMPTES SUR LES COMPTES ANNUELS"));
        foreach (var c in QuestionsDca.Controles)
        {
            var res = Controle(a, c.Id);
            // Niveau de confidentialite 0 : la declaration n'est pas exigee, le controle est sans objet sans rien lire.
            if (c.Id is QuestionsDca.SignatureDeclaration or QuestionsDca.IdentiteSignataireDeclaration)
                Exiger(res.Verdict == Verdict.SansObjet, $"porte fermée / {c.Id} : Sans objet, d'après la base seule (rendu : {res.Verdict} -- {res.Raison})");
            // Le vote de la resolution d'affectation est lu par le CODE avant toute question (lot 16) : tranche a l'etage 1, sans appel.
            else if (c.Id == QuestionsDca.ResolutionApprouvee)
                Exiger(res is { Verdict: Verdict.Conforme, Etage: 1 } && res.Preuve?.DeTrouve.Phrase?.Contains("Cette résolution est adoptée", StringComparison.Ordinal) == true,
                       $"porte fermée / {c.Id} : Conforme par le code (« Cette résolution est adoptée à l'unanimité »), étage 1 (rendu : {res.Verdict} e{res.Etage} -- {res.Raison})");
            // Le signataire et sa qualite sont lus par le CODE (lot 17) : « Le Président, Jean DUPONT » sous le proces-verbal, DUPONT Jean
            // president au registre -- tranches a l'etage 1, sans appel.
            else if (c.Id is QuestionsDca.Signataire or QuestionsDca.QualiteSignataire)
                Exiger(res is { Verdict: Verdict.Conforme, Etage: 1 } && res.Preuve?.DeTrouve.Phrase?.Contains("Jean DUPONT", StringComparison.Ordinal) == true,
                       $"porte fermée / {c.Id} : Conforme par le code (« Le Président, Jean DUPONT »), étage 1 (rendu : {res.Verdict} e{res.Etage} -- {res.Raison})");
            else
                Exiger(res.Verdict == Verdict.JeNeSaisPas && res.Raison.Contains(MoteurAnalyse.IaNonBranchee, StringComparison.Ordinal),
                       $"porte fermée / {c.Id} : Je ne sais pas « lecture IA non branchée » (rendu : {res.Verdict} -- {res.Raison})");
        }
        foreach (var r2 in a.Resultats.Where(x => x.Etage == 2))
            Exiger(r2.Verdict is Verdict.JeNeSaisPas or Verdict.SansObjet, $"porte fermée / {r2.Id} : aucun verdict tranché à l'étage 2 (rendu : {r2.Verdict})");

        // Reglages incomplets ou dangereux : porte fermee, avec la raison, et jamais la valeur fautive recopiee.
        var cleEcrite = "cle-ecrite-par-erreur-" + Guid.NewGuid().ToString("N");
        (string Cas, Dictionary<string, string?> Reglage, string Raison)[] cas =
        [
            ("sans adresse", new() { ["Fournisseur"] = "un-service", ["Modele"] = "m" }, "Adresse absent"),
            ("http hors du poste", new() { ["Fournisseur"] = "un-service", ["Adresse"] = "http://lecture-ia.invalid/v1/chat/completions", ["Modele"] = "m" }, "https est exigé"),
            ("sans modèle", new() { ["Fournisseur"] = "un-service", ["Adresse"] = AdresseFactice.ToString() }, "Modele absent"),
            ("clé en clair", new() { ["Fournisseur"] = "un-service", ["Adresse"] = AdresseFactice.ToString(), ["Modele"] = "m", ["Cle"] = cleEcrite }, "clé est écrite en clair"),
            ("clé à la place du nom", new() { ["Fournisseur"] = "un-service", ["Adresse"] = AdresseFactice.ToString(), ["Modele"] = "m", ["VariableCle"] = "sk-" + cleEcrite }, "n'est pas un nom de variable"),
            ("délai illisible", new() { ["Fournisseur"] = "un-service", ["Adresse"] = AdresseFactice.ToString(), ["Modele"] = "m", ["DelaiSecondes"] = "soixante" }, "DelaiSecondes illisible"),
        ];
        foreach (var (nom, reglage, raison) in cas)
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(reglage.Select(kv => new KeyValuePair<string, string?>($"{OptionsLecteurIa.Section}:{kv.Key}", kv.Value))).Build();
            var o = OptionsLecteurIa.Lire(config);
            var rep = await new LecteurIa(o, transport: service).RepondreAsync(QResolution, ProcesVerbal(), CancellationToken.None);
            Exiger(!rep.Sait && rep.Raison?.StartsWith(MoteurAnalyse.IaNonBranchee, StringComparison.Ordinal) == true && rep.Raison.Contains(raison, StringComparison.Ordinal),
                   $"réglage {nom} : porte fermée « {raison} » (rendu : {rep.Raison})");
            Exiger(rep.Raison?.Contains(cleEcrite, StringComparison.Ordinal) != true, $"réglage {nom} : la valeur fautive n'est pas recopiée dans la raison");
        }
        // Un serveur local en http est admis (le poste lui-meme) : la porte s'ouvre.
        var local = new OptionsLecteurIa { Fournisseur = "serveur-local", Adresse = new Uri("http://127.0.0.1:1/v1/chat/completions"), Modele = "m" };
        Exiger(local.Fermee() is null, $"http vers le poste lui-même : porte ouverte (rendu : {local.Fermee()})");
        Exiger(service.Appels == 0, $"porte fermée : AUCUN appel au service (compté : {service.Appels})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 2. LA REPONSE JUSTE ET CITEE : UN VERDICT TRANCHE
    // ------------------------------------------------------------------------------------------------------------------------------

    private static Dictionary<string, string> ReponsesJustes(string signataire = "Jean DUPONT", string montantPv = "12345,67") => new()
    {
        [QuestionsDca.PresenceSignature] = $$"""{"reponse": "oui", "page": 2, "citation": "Le Président, {{signataire}} (signé)", "valeur": null}""",
        [QuestionsDca.DateLieuSignature] = """{"reponse": "Grenoble", "page": 1, "citation": "le 15 mars 2025, à Grenoble, au siège social", "valeur": "15/03/2025"}""",
        [QuestionsDca.Signataire] = $$"""{"reponse": "{{signataire}}", "page": 2, "citation": "Le Président, {{signataire}} (signé)", "valeur": "{{signataire}}"}""",
        [QuestionsDca.QualiteSignataire] = $$"""{"reponse": "{{signataire}}", "page": 2, "citation": "Le Président, {{signataire}} (signé)", "valeur": "Président"}""",
        [QuestionsDca.ResolutionApprouvee] = """{"reponse": "oui", "page": 2, "citation": "Cette résolution est adoptée à l'unanimité", "valeur": null}""",
        [ReglesDca.ValeurResultatBilan] = """{"reponse": "12 346", "page": 2, "citation": "Résultat de l'exercice (bénéfice ou perte) 12 346 9 870", "valeur": "12346"}""",
        [ReglesDca.ValeurResultatAffectation] = $$"""{"reponse": "{{montantPv}}", "page": 2, "citation": "décide d'affecter le bénéfice de l'exercice, soit 12 345,67 euros", "valeur": "{{montantPv}}"}""",
    };

    private static async Task ReponseJusteAsync()
    {
        Console.WriteLine("=== réponse juste et citée");
        var service = new FauxService();
        service.ParQuestion(ReponsesJustes());
        var a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), Dossier(), ProcesVerbal(), Bilan());
        foreach (var id in new[] { QuestionsDca.PresenceSignature, QuestionsDca.DateLieuSignature, QuestionsDca.Signataire, QuestionsDca.QualiteSignataire, QuestionsDca.ResolutionApprouvee })
        {
            var r = Controle(a, id);
            Exiger(r.Verdict == Verdict.Conforme, $"réponse juste / {id} : Conforme (rendu : {r.Verdict} -- {r.Raison})");
            Exiger(r.Preuve is { DeTrouve: { Piece: "PV AGO 2025.pdf", Page: > 0, Phrase.Length: > 0 } } p && p.DAttendu.Complete && GardeCitation.SurLaPage(p.DeTrouve.Phrase!, ProcesVerbal().Pages[p.DeTrouve.Page!.Value - 1].Texte),
                   $"réponse juste / {id} : la preuve cite la pièce, la page et une phrase qui y est (rendu : {r.Preuve?.DeTrouve})");
        }
        Exiger(Controle(a, QuestionsDca.Signataire).Raison.Contains("DUPONT Jean (Président)", StringComparison.Ordinal), "signataire : comparé par le code au dirigeant inscrit");
        Exiger(Controle(a, QuestionsDca.DateLieuSignature).Raison.Contains("assemblée du 15/03/2025 à Grenoble", StringComparison.Ordinal), "date et lieu : lus et comparés à la clôture");
        // Non applicables a ce depot : Sans objet, preuve de la base, sans question.
        foreach (var id in new[] { QuestionsDca.AssocieUnique, QuestionsDca.SignatureDeclaration, QuestionsDca.IdentiteSignataireDeclaration, QuestionsDca.TypeRapportCac, QuestionsDca.SignatureCac })
        {
            var r = Controle(a, id);
            Exiger(r.Verdict == Verdict.SansObjet && r.Preuve is { } p && p.DeTrouve.Complete && p.DAttendu.Complete, $"{id} : Sans objet, preuve complète (rendu : {r.Verdict} -- {r.Raison})");
        }
        var sansObjet = QuestionsDca.Controles.Where(c => c.Id is QuestionsDca.AssocieUnique or QuestionsDca.SignatureDeclaration or QuestionsDca.IdentiteSignataireDeclaration
                                                               or QuestionsDca.TypeRapportCac or QuestionsDca.SignatureCac)
                                      .Select(c => "Question : " + c.Question.Texte).ToList();
        Exiger(service.Recues.All(x => !sansObjet.Any(FauxService.Utilisateur(x.Corps).StartsWith)), "aucune question posée pour un contrôle sans objet");

        // Le code tranche Non conforme : un signataire qui n'est pas un dirigeant, une assemblee avant la cloture.
        service.ParQuestion(new(ReponsesJustes("Paul MARTIN"))
        {
            [QuestionsDca.DateLieuSignature] = """{"reponse": "Grenoble", "page": 1, "citation": "approuve les comptes de l'exercice clos le 31 décembre 2024", "valeur": "31/12/2024"}""",
        });
        a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), Dossier(), ProcesVerbal("Paul MARTIN"), Bilan());
        Exiger(Controle(a, QuestionsDca.Signataire).Verdict == Verdict.NonConforme && Controle(a, QuestionsDca.Signataire).MotifReclamation is null,
               $"signataire « Paul MARTIN » : Non conforme par le code, sans motif de réclamation (rendu : {Controle(a, QuestionsDca.Signataire).Verdict} -- {Controle(a, QuestionsDca.Signataire).Raison})");
        // Lieu absent de la phrase citee : le code ne le prend pas.
        Exiger(Controle(a, QuestionsDca.DateLieuSignature).Verdict == Verdict.JeNeSaisPas && Controle(a, QuestionsDca.DateLieuSignature).Raison.Contains("ne se lit pas dans la phrase citée", StringComparison.Ordinal),
               $"date et lieu : un lieu absent de la phrase citée n'est pas pris (rendu : {Controle(a, QuestionsDca.DateLieuSignature).Raison})");
        service.ParQuestion(new(ReponsesJustes())
        {
            [QuestionsDca.DateLieuSignature] = """{"reponse": "Grenoble", "page": 1, "citation": "L'an deux mille vingt-cinq, le 15 mars 2025, à Grenoble", "valeur": "15/03/2025"}""",
        });
        var avant = Dossier() with { Flux = Dossier().Flux with { DateCloture = new DateTime(2025, 6, 30) } };
        a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), avant, ProcesVerbal(), Bilan());
        Exiger(Controle(a, QuestionsDca.DateLieuSignature) is { Verdict: Verdict.NonConforme, MotifReclamation.Length: > 0 } dl && dl.Raison.Contains("AVANT la clôture", StringComparison.Ordinal),
               $"assemblée avant la clôture : Non conforme avec motif (rendu : {Controle(a, QuestionsDca.DateLieuSignature).Verdict} -- {Controle(a, QuestionsDca.DateLieuSignature).Raison})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 3. LA CITATION INVENTEE
    // ------------------------------------------------------------------------------------------------------------------------------

    private static async Task CitationInventeeAsync()
    {
        Console.WriteLine("=== citation inventée");
        var service = new FauxService();
        service.ParQuestion(new(ReponsesJustes())
        {
            // La phrase n'existe nulle part dans le proces-verbal : la lecture l'a inventee.
            [QuestionsDca.ResolutionApprouvee] = """{"reponse": "oui", "page": 2, "citation": "L'assemblée approuve à l'unanimité l'affectation du résultat proposée", "valeur": null}""",
        });
        // Sans la phrase du vote, le code ne tranche pas (lot 16) : la question est posee, et sa citation inventee est ecartee.
        var a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), Dossier(), ProcesVerbal(vote: false), Bilan());
        var r = Controle(a, QuestionsDca.ResolutionApprouvee);
        Exiger(r.Verdict == Verdict.JeNeSaisPas && r.Raison.Contains("citation introuvable page 2", StringComparison.Ordinal),
               $"CITATION INVENTÉE : « Je ne sais pas : citation introuvable page 2 », jamais Conforme (rendu : {r.Verdict} -- {r.Raison})");

        // Une vraie phrase, mais citee a la mauvaise page : ecartee, et le greffier sait ou elle est.
        var ia = new LecteurIa(Ouvertes(), transport: service);
        service.Repondre = (_, _) => Task.FromResult(FauxService.Chat("""{"reponse": "oui", "page": 1, "citation": "Cette résolution est adoptée à l'unanimité", "valeur": null}"""));
        var rep = await ia.RepondreAsync(QResolution, ProcesVerbal(), CancellationToken.None);
        Exiger(!rep.Sait && rep.Raison == "citation introuvable page 1 (elle se lit page 2 : la page citée est fausse)", $"phrase vraie, page fausse : écartée (rendu : {rep.Raison})");

        // Un mot change suffit.
        service.Repondre = (_, _) => Task.FromResult(FauxService.Chat("""{"reponse": "oui", "page": 2, "citation": "Cette résolution est rejetée à l'unanimité", "valeur": null}"""));
        rep = await ia.RepondreAsync(QResolution, ProcesVerbal(), CancellationToken.None);
        Exiger(!rep.Sait && rep.Raison == "citation introuvable page 2", $"un mot changé : citation introuvable (rendu : {rep.Raison})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 4. LES REPONSES CASSEES
    // ------------------------------------------------------------------------------------------------------------------------------

    private static async Task ReponsesCasseesAsync()
    {
        Console.WriteLine("=== réponses cassées");
        async Task Cas(string nom, Func<string, CancellationToken, Task<HttpResponseMessage>> repondre, string raison, OptionsLecteurIa? options = null)
        {
            var service = new FauxService { Repondre = repondre };
            var ia = new LecteurIa(options ?? Ouvertes(), transport: service);
            var chrono = System.Diagnostics.Stopwatch.StartNew();
            var r = await ia.RepondreAsync(QResolution, ProcesVerbal(), CancellationToken.None);
            Exiger(!r.Sait && r.Raison?.Contains(raison, StringComparison.Ordinal) == true, $"{nom} : Je ne sais pas « {raison} » (rendu : {r.Raison})");
            Exiger(service.Appels == 1, $"{nom} : un appel (compté : {service.Appels})");
            Exiger(chrono.Elapsed < TimeSpan.FromSeconds(4), $"{nom} : rendu sans attendre la fin du service ({chrono.ElapsedMilliseconds} ms)");
        }
        static Func<string, CancellationToken, Task<HttpResponseMessage>> Texte(string contenu) => (_, _) => Task.FromResult(FauxService.Chat(contenu));

        await Cas("JSON cassé (texte libre)", Texte("Oui, la résolution est adoptée (page 2)."), "réponse IA illisible : JSON attendu");
        await Cas("JSON cassé (coupé)", Texte("""{"reponse": "oui", "page": 2, "citation": "Cette résolution est adop"""), "réponse IA illisible");
        await Cas("JSON sans page", Texte("""{"reponse": "oui", "citation": "Cette résolution est adoptée à l'unanimité"}"""), "champ « page » absent");
        await Cas("JSON sans citation", Texte("""{"reponse": "oui", "page": 2}"""), "champ « citation » absent");
        await Cas("réponse ni oui ni non", Texte("""{"reponse": "probablement", "page": 2, "citation": "Cette résolution est adoptée à l'unanimité"}"""), "doit valoir oui ou non");
        await Cas("corps hors format chat", (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>passerelle</html>") }), "format « chat completions » attendu");
        await Cas("délai dépassé", async (_, ct) => { await Task.Delay(TimeSpan.FromSeconds(20), ct); return FauxService.Chat("{}"); }, "s dépassé : le service de lecture n'a pas répondu", Ouvertes(delaiS: 0.3));
        await Cas("page hors document", Texte("""{"reponse": "oui", "page": 9, "citation": "Cette résolution est adoptée à l'unanimité"}"""), "page 9 inexistante dans « PV AGO 2025.pdf » (2 page(s))");
        await Cas("service en erreur", (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("erreur interne : Jean DUPONT") }), "service de lecture en erreur (HTTP 500)");
        await Cas("la lecture ne sait pas", Texte("""{"je_ne_sais_pas": true, "raison": "la page 2 est coupée"}"""), "la lecture IA ne sait pas : la page 2 est coupée");
        await Cas("citation trop courte", Texte("""{"reponse": "oui", "page": 2, "citation": "adoptée"}"""), "citation trop courte");
        await Cas("citation = page entière", Texte($$"""{"reponse": "oui", "page": 2, "citation": "{{new string('x', 600)}}"}"""), "citation trop longue");

        // Le delai depasse n'est pas confondu avec l'annulation de l'appelant : celle-la remonte.
        var lent = new FauxService { Repondre = async (_, ct) => { await Task.Delay(TimeSpan.FromSeconds(20), ct); return FauxService.Chat("{}"); } };
        using var annule = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var remonte = false;
        try { await new LecteurIa(Ouvertes(), transport: lent).RepondreAsync(QResolution, ProcesVerbal(), annule.Token); }
        catch (OperationCanceledException) { remonte = true; }
        Exiger(remonte, "annulation demandée par l'appelant : elle remonte (ce n'est pas un délai du service)");

        // L'analyse entiere : une reponse cassee ne devient jamais un verdict.
        var service = new FauxService();
        service.ParQuestion(new(ReponsesJustes()) { [QuestionsDca.ResolutionApprouvee] = "Oui." });
        var a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), Dossier(), ProcesVerbal(vote: false), Bilan());
        Exiger(Controle(a, QuestionsDca.ResolutionApprouvee) is { Verdict: Verdict.JeNeSaisPas } j && j.Raison.Contains("réponse IA illisible", StringComparison.Ordinal),
               $"analyse : JSON cassé = Je ne sais pas « réponse IA illisible » (rendu : {Controle(a, QuestionsDca.ResolutionApprouvee).Raison})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 5. LES MONTANTS : COMPARES PAR LE CODE
    // ------------------------------------------------------------------------------------------------------------------------------

    private static async Task MontantsParLeCodeAsync()
    {
        Console.WriteLine("=== montants bilan / procès-verbal");
        var service = new FauxService();
        service.ParQuestion(ReponsesJustes());
        var a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), Dossier(), ProcesVerbal(), Bilan());
        var r = Controle(a, ReglesDca.ResultatBilanPv);
        // Au centime (lot 16, dca-1.6.0) : un bilan arrondi a l'euro ne prouve pas les centimes du PV -- avant, un euro d'ecart passait Conforme.
        Exiger(r.Verdict == Verdict.JeNeSaisPas && r.Raison.Contains("au centime, ils ne concordent pas", StringComparison.Ordinal),
               $"bilan 12 346 et PV 12 345,67 : écart d'arrondi, Je ne sais pas, jamais Conforme (rendu : {r.Verdict} -- {r.Raison} -- {r.Preuve})");
        a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), Dossier(), ProcesVerbal(montant: "12 346"), Bilan());
        r = Controle(a, ReglesDca.ResultatBilanPv);
        Exiger(r.Verdict == Verdict.Conforme && r.Preuve is { DeTrouve.Page: 2, DAttendu.Piece: "Bilan 2024.pdf" },
               $"jumeau : bilan 12 346 et PV 12 346 : Conforme par le code, preuves PV et bilan (rendu : {r.Verdict} -- {r.Raison} -- {r.Preuve})");

        // Le PV affecte un autre montant : le code le voit.
        service.ParQuestion(new(ReponsesJustes()) { [ReglesDca.ValeurResultatAffectation] = """{"reponse": "13 000", "page": 2, "citation": "décide d'affecter le bénéfice de l'exercice, soit 13 000 euros", "valeur": "13000"}""" });
        a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), Dossier(), ProcesVerbal(montant: "13 000"), Bilan());
        r = Controle(a, ReglesDca.ResultatBilanPv);
        Exiger(r.Verdict == Verdict.NonConforme && r.MotifReclamation is { Length: > 0 } && a.TexteReclamation?.Contains(r.MotifReclamation, StringComparison.Ordinal) == true,
               $"bilan 12 346 et PV 13 000 : Non conforme par le code, motif dans le texte de réclamation (rendu : {r.Verdict} -- {r.Raison})");

        // La lecture cite la bonne phrase mais donne un autre chiffre : ecartee, le code ne compare rien.
        service.ParQuestion(new(ReponsesJustes()) { [ReglesDca.ValeurResultatAffectation] = """{"reponse": "13 000", "page": 2, "citation": "décide d'affecter le bénéfice de l'exercice, soit 12 345,67 euros", "valeur": "13000"}""" });
        a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), Dossier(), ProcesVerbal(), Bilan());
        r = Controle(a, ReglesDca.ResultatBilanPv);
        Exiger(r.Verdict == Verdict.JeNeSaisPas && r.Raison.Contains("la valeur « 13000 » ne se lit pas dans la citation page 2", StringComparison.Ordinal),
               $"montant absent de la phrase citée : Je ne sais pas (rendu : {r.Verdict} -- {r.Raison})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 6. LE CATALOGUE : APPLICABILITE ET JUGEMENTS DU CODE
    // ------------------------------------------------------------------------------------------------------------------------------

    private static async Task CatalogueAsync()
    {
        Console.WriteLine("=== catalogue");
        var ids = QuestionsDca.Controles.Select(c => c.Id).ToList();
        var autres = ReglesDca.ControlesEtage1.Select(c => c.Id).Concat(ReglesDca.ControlesSurValeurs.Select(c => c.Id)).ToHashSet();
        Exiger(ids.Count == 10 && ids.Distinct().Count() == ids.Count && !ids.Any(autres.Contains), $"10 contrôles, ids uniques et distincts de l'étage 1 ({string.Join(", ", ids)})");
        foreach (var c in QuestionsDca.Controles)
            Exiger(c.Libelle.Length > 0 && c.Theme.Length > 0 && c.Question.Id == c.Id && c.Question.Texte.Length > 40, $"{c.Id} : libellé, thème, question fermée");
        foreach (var forme in Enum.GetValues<FormeReponse>())
        {
            var consigne = QuestionsDca.Consigne(forme);
            Exiger(consigne.Contains("\"je_ne_sais_pas\": true", StringComparison.Ordinal) && consigne.Contains("\"citation\"", StringComparison.Ordinal) && consigne.Contains("\"page\"", StringComparison.Ordinal),
                   $"consigne {forme} : JSON strict reponse / page / citation / valeur, ou je_ne_sais_pas + raison");
        }

        // Commissaire aux comptes et associe unique : la question est posee, le code juge.
        var service = new FauxService();
        service.ParQuestion(new(ReponsesJustes())
        {
            [QuestionsDca.TypeRapportCac] = """{"reponse": "Rapport spécial du commissaire aux comptes sur les conventions réglementées", "page": 1, "citation": "RAPPORT SPÉCIAL DU COMMISSAIRE AUX COMPTES SUR LES CONVENTIONS RÉGLEMENTÉES", "valeur": "Rapport spécial du commissaire aux comptes sur les conventions réglementées"}""",
            [QuestionsDca.SignatureCac] = """{"reponse": "oui", "page": 2, "citation": "Cabinet AUDIT DU BANC, représenté par Marie DURAND", "valeur": null}""",
            [QuestionsDca.AssocieUnique] = """{"reponse": "non", "page": 1, "citation": "les associés de la société BOULANGERIE DES ESSAIS se sont réunis en assemblée générale ordinaire", "valeur": null}""",
        });
        var a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), Dossier(associeUnique: true, cac: true), ProcesVerbal(),
                                    Bilan(), RapportCac("RAPPORT SPÉCIAL DU COMMISSAIRE AUX COMPTES SUR LES CONVENTIONS RÉGLEMENTÉES"));
        Exiger(Controle(a, QuestionsDca.TypeRapportCac) is { Verdict: Verdict.NonConforme, MotifReclamation.Length: > 0 },
               $"rapport spécial déposé : Non conforme avec motif (rendu : {Controle(a, QuestionsDca.TypeRapportCac).Verdict} -- {Controle(a, QuestionsDca.TypeRapportCac).Raison})");
        Exiger(Controle(a, QuestionsDca.SignatureCac).Verdict == Verdict.Conforme, $"rapport du commissaire signé : Conforme (rendu : {Controle(a, QuestionsDca.SignatureCac).Raison})");
        Exiger(Controle(a, QuestionsDca.AssocieUnique) is { Verdict: Verdict.NonConforme, MotifReclamation: null },
               $"associé unique au registre, assemblée dans le PV : alerte sans motif (rendu : {Controle(a, QuestionsDca.AssocieUnique).Verdict} -- {Controle(a, QuestionsDca.AssocieUnique).Raison})");
        Exiger(a.TexteReclamation?.Contains("rapport sur les comptes annuels", StringComparison.Ordinal) == true, "texte de réclamation : le motif du rapport du commissaire y est");

        service.ParQuestion(new(ReponsesJustes())
        {
            [QuestionsDca.TypeRapportCac] = """{"reponse": "Rapport du commissaire aux comptes sur les comptes annuels", "page": 1, "citation": "RAPPORT DU COMMISSAIRE AUX COMPTES SUR LES COMPTES ANNUELS", "valeur": "Rapport du commissaire aux comptes sur les comptes annuels"}""",
            [QuestionsDca.SignatureCac] = """{"reponse": "non", "page": 2, "citation": "Le commissaire aux comptes Cabinet AUDIT DU BANC", "valeur": null}""",
        });
        a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), Dossier(cac: true), ProcesVerbal(), Bilan(),
                                RapportCac("RAPPORT DU COMMISSAIRE AUX COMPTES SUR LES COMPTES ANNUELS"));
        Exiger(Controle(a, QuestionsDca.TypeRapportCac).Verdict == Verdict.Conforme, $"rapport sur les comptes annuels : Conforme (rendu : {Controle(a, QuestionsDca.TypeRapportCac).Raison})");
        // Une signature manuscrite est une image : « non » ne vaut pas absence.
        Exiger(Controle(a, QuestionsDca.SignatureCac) is { Verdict: Verdict.JeNeSaisPas } s && s.Raison.Contains("signature manuscrite (image)", StringComparison.Ordinal),
               $"aucune mention de signature : Je ne sais pas, jamais Non conforme (rendu : {Controle(a, QuestionsDca.SignatureCac).Verdict})");

        // Le signataire de la declaration de confidentialite (lot 11) : la question n'est posee que si la declaration est exigee (niveau 1),
        // et le code compare le nom lu aux dirigeants inscrits.
        static PieceFlux Declaration(string signataire) => new("Déclaration de confidentialité.pdf",
            [new PagePiece(1, $"DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS\nLa société BOULANGERIE DES ESSAIS, représentée par {signataire}, " +
                              $"déclare que ses comptes annuels ne seront pas rendus publics.\nSigné par : {signataire}")],
            [new Reperage(NaturePiece.DeclarationConfidentialite, 1, "DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS")]);
        var niveau1 = Dossier() with { Inpi = new FluxInpi { Lu = true, NiveauConfidentialite = 1, BilanConfidentiel = true } };
        foreach (var (nom, verdict) in new[] { ("Jean DUPONT", Verdict.Conforme), ("Paul MARTIN", Verdict.NonConforme) })
        {
            service.ParQuestion(new(ReponsesJustes())
            {
                [QuestionsDca.IdentiteSignataireDeclaration] = $$"""{"reponse": "{{nom}}", "page": 1, "citation": "Signé par : {{nom}}", "valeur": "{{nom}}"}""",
            });
            a = await AnalyserAsync(new LecteurIa(Ouvertes(), transport: service), niveau1, ProcesVerbal(), Bilan(), Declaration(nom));
            var r = Controle(a, QuestionsDca.IdentiteSignataireDeclaration);
            Exiger(r.Verdict == verdict && r.MotifReclamation is null, $"signataire de la déclaration « {nom} » : {verdict}, sans motif de réclamation (rendu : {r.Verdict} -- {r.Raison})");
        }

        // Les noms : compares par le code.
        Exiger(QuestionsDca.MemeNom("M. Jean DUPONT", "DUPONT Jean") && QuestionsDca.MemeNom("J. Dupont", "DUPONT Jean") && QuestionsDca.MemeNom("Jean Dupont", "DUPONT Jean Pierre"),
               "même nom : civilité, initiale, ordre et casse ignorés");
        Exiger(!QuestionsDca.MemeNom("Paul DUPONT", "DUPONT Jean") && !QuestionsDca.MemeNom("Jean", "DUPONT Jean") && !QuestionsDca.MemeNom("", "DUPONT Jean"),
               "autre nom : un autre prénom, ou le prénom seul, ne désignent pas le dirigeant");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 7. LA CLE ET LE JOURNAL
    // ------------------------------------------------------------------------------------------------------------------------------

    private sealed class JournalDuBanc : ILogger
    {
        public readonly List<string> Lignes = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lignes) Lignes.Add(formatter(state, exception) + (exception is null ? "" : " " + exception));
        }
    }

    private static async Task CleEtJournalAsync()
    {
        Console.WriteLine("=== clé et journal");
        const string variable = "RIGV3_BANC_LECTURE_IA_CLE";
        var cle = "cle-du-banc-" + Guid.NewGuid().ToString("N");
        var service = new FauxService();
        service.ParQuestion(ReponsesJustes());
        var journal = new JournalDuBanc();

        Environment.SetEnvironmentVariable(variable, null);
        var r = await new LecteurIa(Ouvertes(variableCle: variable), journal, service).RepondreAsync(QResolution, ProcesVerbal(), CancellationToken.None);
        Exiger(!r.Sait && r.Raison?.Contains($"{variable}, qui doit porter la clé, n'est pas posée", StringComparison.Ordinal) == true && service.Appels == 0,
               $"variable de la clé absente : Je ne sais pas, aucun appel (rendu : {r.Raison}, {service.Appels} appel(s))");

        Environment.SetEnvironmentVariable(variable, cle);
        try
        {
            await AnalyserAsync(new LecteurIa(Ouvertes(variableCle: variable), journal, service), Dossier(), ProcesVerbal(), Bilan());
            Exiger(service.Recues.Count > 0 && service.Recues.All(x => x.Autorisation == $"Bearer {cle}"), "la clé de la variable part dans l'en-tête Authorization, et là seulement");
            Exiger(service.Recues.All(x => !x.Corps.Contains(cle, StringComparison.Ordinal)), "la clé n'est jamais dans le corps de la requête");
            var requete = JsonNode.Parse(service.Recues[0].Corps)!;
            Exiger(requete["model"]?.GetValue<string>() == "modele-du-banc" && requete["temperature"]?.GetValue<int>() == 0
                   && requete["messages"]![0]!["role"]!.GetValue<string>() == "system" && requete["messages"]![1]!["role"]!.GetValue<string>() == "user",
                   "requête au format « chat completions » : model, temperature 0, messages system + user");
        }
        finally { Environment.SetEnvironmentVariable(variable, null); }

        // Une reponse ecartee et une erreur passent aussi par le journal.
        service.Repondre = (_, _) => Task.FromResult(FauxService.Chat("""{"reponse": "oui", "page": 2, "citation": "Jean DUPONT approuve seul à Grenoble", "valeur": null}"""));
        await new LecteurIa(Ouvertes(), journal, service).RepondreAsync(QResolution, ProcesVerbal(), CancellationToken.None);
        Exiger(journal.Lignes.Count >= 8, $"chaque question laisse une ligne au journal ({journal.Lignes.Count})");
        Exiger(journal.Lignes.Any(l => l.Contains("citation introuvable", StringComparison.Ordinal)), "le journal dit l'issue (« citation introuvable »)");
        string[] interdits = ["DUPONT", "Dupont", "Grenoble", "unanimité", "PV AGO", "Bilan 2024", "BOULANGERIE", "12 345", "12346", "résolution est adoptée", cle];
        var fuites = journal.Lignes.Where(l => interdits.Any(i => l.Contains(i, StringComparison.Ordinal))).ToList();
        Exiger(fuites.Count == 0, $"le journal ne porte ni phrase citée, ni nom, ni fichier, ni montant, ni clé : {string.Join(" | ", fuites)}");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 8. LES LIMITES DU DOSSIER
    // ------------------------------------------------------------------------------------------------------------------------------

    private static async Task LimitesDuDossierAsync()
    {
        Console.WriteLine("=== limites du dossier");
        var service = new FauxService { Repondre = (_, _) => Task.FromResult(FauxService.Chat("""{"reponse": "oui", "page": 3, "citation": "La troisième page porte la signature du gérant", "valeur": null}""")) };
        var longue = new PieceFlux("Liasse.pdf",
            [new PagePiece(1, "Première page de la liasse fiscale"), new PagePiece(2, "Deuxième page de la liasse fiscale"),
             new PagePiece(3, "La troisième page porte la signature du gérant")], []);
        var ia = new LecteurIa(Ouvertes(pages: 2), transport: service);
        var r = await ia.RepondreAsync(QResolution, longue, CancellationToken.None);
        var envoye = FauxService.Utilisateur(service.Recues[^1].Corps);
        Exiger(envoye.Contains("=== PAGE 1 ===", StringComparison.Ordinal) && envoye.Contains("=== PAGE 2 ===", StringComparison.Ordinal) && !envoye.Contains("=== PAGE 3 ===", StringComparison.Ordinal)
               && !envoye.Contains("troisième page", StringComparison.Ordinal), "limite de 2 pages : seules les pages 1 et 2 partent");
        Exiger(!r.Sait && r.Raison?.StartsWith("page 3 non transmise à la lecture IA", StringComparison.Ordinal) == true, $"citation d'une page non transmise : écartée (rendu : {r.Raison})");
        var appels = service.Appels;
        r = await ia.RepondreAsync(QResolution, ProcesVerbal(), CancellationToken.None);
        Exiger(!r.Sait && r.Raison == "limite de 2 pages par dossier atteinte : « PV AGO 2025.pdf » n'est pas transmise" && service.Appels == appels,
               $"limite atteinte : la pièce suivante ne part pas (rendu : {r.Raison}, {service.Appels - appels} appel(s))");
        // Les pages deja transmises se reposent sans compter de nouveau.
        r = await ia.RepondreAsync(QResolution, longue, CancellationToken.None);
        Exiger(service.Appels == appels + 1, "pages déjà transmises : la question suivante sur la même pièce part");

        // Une piece sans texte ne part pas.
        var scan = new PieceFlux("Scan.pdf", [new PagePiece(1, "", "page sans texte (scan ?)")], [new Reperage(NaturePiece.AffectationResultat, 1, "")]);
        appels = service.Appels;
        r = await new LecteurIa(Ouvertes(), transport: service).RepondreAsync(QResolution, scan, CancellationToken.None);
        Exiger(!r.Sait && r.Raison?.StartsWith("pièce illisible (Scan.pdf, page 1", StringComparison.Ordinal) == true && service.Appels == appels,
               $"pièce sans texte : Je ne sais pas « pièce illisible », aucun appel (rendu : {r.Raison})");

        // Le delai du dossier : passe, plus aucune question ne part.
        service.ParQuestion(ReponsesJustes());
        ia = new LecteurIa(Ouvertes(delaiDossierS: 0.3), transport: service);
        r = await ia.RepondreAsync(QResolution, ProcesVerbal(), CancellationToken.None);
        Exiger(r.Sait, $"délai du dossier : la première question part (rendu : {r.Raison})");
        await Task.Delay(400);
        appels = service.Appels;
        r = await ia.RepondreAsync(QResolution, ProcesVerbal(), CancellationToken.None);
        Exiger(!r.Sait && r.Raison?.Contains("par dossier dépassé", StringComparison.Ordinal) == true && service.Appels == appels,
               $"délai du dossier dépassé : question non posée (rendu : {r.Raison})");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 9. LA NORMALISATION DE LA GARDE
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void Normalisation()
    {
        Console.WriteLine("=== normalisation");
        (string Citation, string Page, bool Attendu, string Quoi)[] cas =
        [
            ("L'ASSEMBLEE GENERALE APPROUVE LES COMPTES", "L’assemblée générale approuve les comptes.", true, "casse, accents, apostrophe typographique"),
            ("approuve les comptes de l'exercice", "approuve   les\r\ncomptes  de\tl’exercice", true, "espaces, tabulations, retours à la ligne"),
            ("le procès-verbal de l'assemblée", "le procès–verbal de l’assemblée", true, "tiret demi-cadratin"),
            ("le procès-verbal de l'assemblée", "le procès\u2011verbal de l’assemblée", true, "trait d'union insécable"),
            ("les comptes sont certifiés réguliers", "les comptes sont certiﬁés réguliers", true, "ligature fi"),
            ("une oeuvre de la société", "une œuvre de la société", true, "ligature oe"),
            ("la signature du président", "la signa-\nture du président", true, "césure en fin de ligne"),
            ("soit 12 345,67 euros", "soit 12\u202f345,67\u00a0euros", true, "espaces insécables dans un montant"),
            ("« Cette résolution est adoptée. »", "Cette résolution est adoptée à l'unanimité", true, "guillemets et point autour de la citation"),
            ("soit 13 345,67 euros", "soit 12 345,67 euros", false, "un autre chiffre"),
            ("soit 1 234 567 euros", "soit 12 345,67 euros", false, "une virgule déplacée change le montant"),
            ("Cette résolution est rejetée", "Cette résolution est adoptée", false, "un autre mot"),
            ("adoptée à l'unanimité des présents", "adoptée à l'unanimité", false, "une phrase plus longue que la page"),
        ];
        foreach (var (citation, page, attendu, quoi) in cas)
            Exiger(GardeCitation.SurLaPage(citation, page) == attendu, $"normalisation ({quoi}) : « {citation} » {(attendu ? "trouvée" : "introuvable")} dans « {page} »");

        Exiger(GardeCitation.MontantDans("soit 12 345,67 euros", 12345.67m) && GardeCitation.MontantDans("Résultat 12 346 9 870", 12346m)
               && GardeCitation.MontantDans("Résultat 12 346 9 870", 9870m) && GardeCitation.MontantDans("Perte (12 345)", -12345m)
               && GardeCitation.MontantDans("1.234.567,89 €", 1234567.89m), "montant lu dans la citation : séparateurs, colonne N-1 voisine, perte entre parenthèses");
        Exiger(!GardeCitation.MontantDans("soit 12 345,67 euros", 1234m) && !GardeCitation.MontantDans("soit 12 345,67 euros", 1234567m)
               && !GardeCitation.MontantDans("exercice 2024, soit 345 euros", 2024345m), "montant absent de la citation : refusé (groupes séparés par autre chose qu'un blanc)");
        Exiger(GardeCitation.DateDans("le 15 mars 2025, à Grenoble", new DateTime(2025, 3, 15)) && GardeCitation.DateDans("Fait le 15/03/25", new DateTime(2025, 3, 15))
               && GardeCitation.DateDans("le 1er avril 2025", new DateTime(2025, 4, 1)) && GardeCitation.DateDans("le 05.04.2025", new DateTime(2025, 4, 5)),
               "date lue dans la citation : en lettres, en chiffres, « 1er »");
        Exiger(!GardeCitation.DateDans("le 15 mars 2025", new DateTime(2025, 3, 16)) && !GardeCitation.DateDans("le 115/03/2025", new DateTime(2025, 3, 15)),
               "date absente de la citation : refusée");
        Exiger(GardeCitation.MotsDans("DUPONT Jean", "Le Président, Jean Dupont (signé)") && !GardeCitation.MotsDans("Paul DUPONT", "Le Président, Jean Dupont"),
               "mots d'un nom lus dans la citation, dans n'importe quel ordre ; un autre prénom refusé");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 10. LE CONTRAT DE REPONSE
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void ContratDeReponse()
    {
        Console.WriteLine("=== contrat de réponse");
        var r = QuestionsDca.LireReponse("```json\n{\"reponse\": \"Oui.\", \"page\": \"2\", \"citation\": \"Cette résolution est adoptée\"}\n```", FormeReponse.OuiNon);
        Exiger(r is { Sait: true, Reponse: "oui", Page: 2 }, $"bloc ```json``` toléré, page en chaîne, « Oui. » lu oui (rendu : {r})");
        r = QuestionsDca.LireReponse("""{"reponse": "perte", "page": 2, "citation": "perte de l'exercice (12 345,67)", "valeur": "-12 345,67"}""", FormeReponse.Montant);
        Exiger(r is { Sait: true, Valeur: "-12345.67" }, $"montant normalisé « -12345.67 » (rendu : {r.Valeur})");
        r = QuestionsDca.LireReponse("""{"reponse": "Grenoble", "page": 1, "citation": "le 15 mars 2025 à Grenoble", "valeur": "2025-03-15"}""", FormeReponse.Date);
        Exiger(r is { Sait: true, Valeur: "15/03/2025", Reponse: "Grenoble" }, $"date normalisée jj/mm/aaaa (rendu : {r.Valeur})");
        foreach (var (contenu, forme, raison) in new (string, FormeReponse, string)[]
                 {
                     ("[1, 2]", FormeReponse.OuiNon, "un objet JSON est attendu"),
                     ("""{"reponse": "oui", "page": 0, "citation": "Cette résolution est adoptée"}""", FormeReponse.OuiNon, "champ « page »"),
                     ("""{"reponse": "oui", "page": 2, "citation": "Cette résolution est adoptée",}""", FormeReponse.OuiNon, "JSON attendu"),
                     ("""{"reponse": "x", "page": 2, "citation": "Cette résolution est adoptée", "valeur": "beaucoup"}""", FormeReponse.Montant, "n'est pas un montant"),
                     ("""{"reponse": "x", "page": 2, "citation": "Cette résolution est adoptée", "valeur": "15 mars"}""", FormeReponse.Date, "n'est pas une date"),
                     ("", FormeReponse.Texte, "réponse vide"),
                 })
        {
            var l = QuestionsDca.LireReponse(contenu, forme);
            Exiger(!l.Sait && l.Raison?.StartsWith("réponse IA illisible", StringComparison.Ordinal) == true && l.Raison.Contains(raison, StringComparison.Ordinal),
                   $"contrat : « {contenu} » illisible « {raison} » (rendu : {l.Raison})");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // 11. AUCUNE ADRESSE DE SERVICE REEL NI CLE DANS LE DEPOT
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void SansAdresseNiCle()
    {
        Console.WriteLine("=== aucune adresse ni clé");
        var racine = new DirectoryInfo(AppContext.BaseDirectory);
        while (racine is not null && !Directory.Exists(Path.Combine(racine.FullName, "tests", "AnalyseDcaIaCheck"))) racine = racine.Parent;
        if (racine is null) { Exiger(false, "racine du dépôt introuvable au-dessus de " + AppContext.BaseDirectory); return; }
        var fichiers = new[] { "Serveur/Socle/AnalyseDepots/LecteurIa.cs", "Serveur/Socle/AnalyseDepots/QuestionsDca.cs", "Serveur/Socle/AnalyseDepots/GardeCitation.cs",
                               "tests/AnalyseDcaIaCheck/Program.cs", "tests/AnalyseDcaIaCheck/AnalyseDcaIaCheck.csproj" }
            .Concat(Directory.GetFiles(Path.Combine(racine.FullName, "Serveur"), "appsettings*.json").Select(f => Path.GetRelativePath(racine.FullName, f)))
            .ToList();
        // Le motif est assemble : ecrit d'un bloc, il serait lui-meme une « adresse » dans ce fichier.
        var adresse = new Regex("https?" + ":" + "//([^/\\s\"'<>)]+)", RegexOptions.IgnoreCase);
        var cle = new Regex(@"\b(sk|xai|gsk|pk)-[A-Za-z0-9_\-]{16,}|Bearer\s+[A-Za-z0-9_\-\.]{16,}");
        foreach (var f in fichiers)
        {
            var texte = File.ReadAllText(Path.Combine(racine.FullName, f));
            var hotes = adresse.Matches(texte).Select(m => m.Groups[1].Value.Split(':')[0].ToLowerInvariant())
                               .Where(h => !(h.EndsWith(".invalid", StringComparison.Ordinal) || h is "127.0.0.1" or "localhost")).Distinct().ToList();
            Exiger(hotes.Count == 0, $"{f} : aucune adresse de service réel ({string.Join(", ", hotes)})");
            Exiger(!cle.IsMatch(texte), $"{f} : aucune clé écrite");
            if (f.Contains("appsettings", StringComparison.Ordinal))
                Exiger(!Regex.IsMatch(texte, "\"(Cle|ApiKey)\"\\s*:"), $"{f} : aucune clé de lecture IA en clair");
        }
    }
}

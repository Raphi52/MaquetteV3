using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3Desktop;
using RigV3Desktop.Pont;

// LES VRAIES PIÈCES DANS LA PAGE (plan-000b8029, lot 5, 17/12/2026 ; Pont/DossierDuGreffePieces.cs) : l'arbre, l'historique et l'aperçu, contre un
// faux serveur aux contrats du vrai. Ce que la lecture SQL rend : tests/EcransMainBaseCheck/PiecesDossier.cs.

internal static partial class Programme
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\nfacture du greffe\n%%EOF"), Word = [0xD0, 0xCF, 0x11, 0xE0, 1, 2, 3];

    private static ElementLu Piece(string cle, string libelle, DateTime? du, EtatDocument etat, string extension = "", int? pages = null, int? edition = null, string? adresse = null, string origine = "Dépôt n°B2026/017001 du 04/09/2026")
        => new(cle, libelle, du, origine, new DocumentLu(etat, extension, pages, edition, adresse), []);

    private static ElementLu Dossier(string cle, string libelle, DateTime? du, params ElementLu[] elements) => new(cle, libelle, du, "", null, elements);

    /// <summary>Les rubriques d'un dossier : deux actes au même libellé, un acte non numérisé, quatre éditions, une annonce. <paramref name="recent"/> :
    /// un acte de plus au même libellé, déposé DEVANT les deux autres.</summary>
    private static ElementLu[] Rubriques(bool recent = false)
    {
        var depot = new DateTime(2026, 9, 4);
        ElementLu[] actes =
        [
            Piece("acte-1", "Procès-verbal d'assemblée", new DateTime(2025, 6, 11), EtatDocument.VidiGed, "pdf", 10),
            Piece("acte-2", "Procès-verbal d'assemblée", new DateTime(2025, 6, 24), EtatDocument.VidiGed, "pdf", 11),
            Piece("acte-3", "Compte de résultat", depot, EtatDocument.NonNumerise),
        ];
        return
        [
            Dossier("jointes", "Pièces jointes", null),
            Dossier("actes", "Dépôts d'actes", null, Dossier("depot-10", "Actes du dépôt n°A2026/008570", depot, recent ? [Piece("acte-9", "Procès-verbal d'assemblée", new DateTime(2026, 9, 1), EtatDocument.VidiGed, "pdf", 3), .. actes] : actes)),
            Dossier("comptes", "Dépôts des comptes annuels", null, Dossier("depot-11", "Bilans du dépôt n°B2026/017001 (date clôture : 31/12/2025 sur 12 mois)", depot,
                Dossier("depot-11-editions", "Éditions", null,
                    Piece("edition-100", "Facture du dépôt", new DateTime(2026, 9, 5), EtatDocument.Base, "pdf", 1, 100, origine: "Édition pour ZEIT, demande D2624700012"),
                    Piece("edition-101", "Certificat de dépôt des comptes", new DateTime(2026, 9, 5), EtatDocument.Base, "doc", 1, 101, origine: "Édition pour ZEIT, demande D2624700012"),
                    Piece("edition-102", "Courrier relatif à la clôture", new DateTime(2026, 9, 5), EtatDocument.Absent, "doc"),
                    Piece("edition-103", "Lettre en panne", new DateTime(2026, 9, 5), EtatDocument.Base, "pdf", 1, 103)
                        with { Document = new(EtatDocument.Base, "pdf", 1, 103) { Confidentiel = true } }))),
            Dossier("formalites", "Formalités", null, Dossier("formalite-20", "Formalité n°F22/000094 (n° liaison : G38522000674)", new DateTime(2022, 1, 3),
                Piece("bodacc-30", "Visualiser le bodacc", new DateTime(2022, 1, 9), EtatDocument.Web, adresse: "https://www.bodacc.fr/annonce/detail-annonce/A/1"),
                Piece("bodacc-31", "Annonce piégée", null, EtatDocument.Web, adresse: "file:///C:/Windows/System32/cmd.exe"))),
            Dossier("inscriptions", "Inscriptions privilèges", null),
        ];
    }

    private static void JouerLesPieces(HashSet<string> interdits)
    {
        const string Numero = "2022B00004";
        var serveur = new ServeurDePieces();
        var client = new ClientServeur(new Uri("http://faux-serveur/"), serveur);
        var ouverts = new List<string>();
        var copie = Path.Combine(Path.GetTempPath(), "rigv3-telecharge-" + Guid.NewGuid().ToString("N"));
        var propose = "";
        SessionPlanTravail Session()
        {
            var s = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe), OuvrirDansSonLogiciel = ouverts.Add, ChoisirDestination = nom => { propose = nom; return copie; } };
            s.Initialiser();
            return s;
        }
        static DossierVue D(SessionPlanTravail s) => s.Vue().Dossier!;
        static void Agir(SessionPlanTravail s, string geste, object? valeur = null) => s.Agir(geste, Valeur(valeur));
        static void Ouvrir(SessionPlanTravail s) { Agir(s, "ouvrirNumero", Numero); s.LectureDuDossier.GetAwaiter().GetResult(); s.EchangeEditions.GetAwaiter().GetResult(); }
        // Toutes les lignes de l'arbre, cartes ouvertes : son classeur ne rend que ce qui l'est.
        static List<LigneArbreVue> Lignes(SessionPlanTravail s)
        {
            Agir(s, "arbreDeplier");
            Agir(s, "arbreRubriques", new { domaine = D(s).Arbre.Enfants[0].Id, ouvrir = true });
            static IEnumerable<LigneArbreVue> Toutes(LigneArbreVue l) => l.Enfants.SelectMany(Toutes).Prepend(l);
            return [.. Toutes(D(s).Arbre)];
        }
        static LigneArbreVue Ligne(SessionPlanTravail s, string texte) => Lignes(s).First(l => l.Texte == texte);
        static ApercuVue Cliquer(SessionPlanTravail s, string texte)
        {
            Agir(s, "historiqueOuvrir", Ligne(s, texte).Id);
            s.LectureDuDocument.GetAwaiter().GetResult();
            return D(s).Apercu!.Apercu!;
        }

        // ---- 1. LES PIÈCES REJOIGNENT LA PAGE DÉJÀ LÀ.
        AffairesOuvertes.Oublier();
        AccueilEtat.Charger().EnregistrerArbreGed($"{Greffe}:{Numero}", new ArbreGedEnregistre());
        // Retenues avant la session : elle peut rouvrir d'elle-même l'onglet laissé par le banc d'avant.
        serveur.Retenue = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var plan = Session();
        Agir(plan, "ouvrirNumero", Numero);
        SpinWait.SpinUntil(() => D(plan).AvisPieces is not null, 5000);
        Exiger(D(plan) is { Objet: "ZEIT", AvisPieces: { Etat: "lecture", Relire: false }, Pieces: 1 }, $"le dossier lu, ses pièces pas encore : la page le dit (« {D(plan).AvisPieces?.Texte} »)");
        // L'agent ferme le document pendant ce temps : il reste fermé.
        Agir(plan, "fermerApercu");
        serveur.Retenue.SetResult();
        serveur.Retenue = null;
        plan.LectureDuDossier.GetAwaiter().GetResult();
        var vue = D(plan);
        Exiger(vue is { AvisPieces: null, Apercu: null, Pieces: 10 }, $"les pièces arrivent sans rouvrir ce que l'agent a fermé ({vue.Pieces} pièces)");
        var lignes = Lignes(plan);
        Exiger(D(plan).Arbre.Enfants.Single().Enfants.Select(l => l.Texte).SequenceEqual(["Kbis à jour", "Informations du dossier", "Pièces jointes", "Dépôts d'actes", "Dépôts des comptes annuels", "Formalités", "Inscriptions privilèges"]),
            $"l'arbre : l'extrait, les informations, puis les rubriques de RIG v2 dans leur ordre ({string.Join(", ", D(plan).Arbre.Enfants.Single().Enfants.Select(l => l.Texte))})");
        Exiger(Ligne(plan, "Pièces jointes") is { Vide: true, Compte: null } && Ligne(plan, "Dépôts d'actes") is { Compte: 3, Derniere: "04/09/2026" } && lignes.Single(l => l.Texte == "Actes du dépôt n°A2026/008570") is { Date: "04/09/2026", Compte: 3 }
               && lignes.Count(l => l is { Texte: "Procès-verbal d'assemblée", Pages: 10 or 11 }) == 2,
            "une rubrique sans pièce reste là et le dit ; un dépôt porte sa date et le nombre de ses pièces, un acte ses pages");
        var dates = D(plan).Historique.Select(h => DateTime.ParseExact(h.Date, "dd/MM/yyyy", null)).ToList();
        Exiger(dates.SequenceEqual(dates.OrderByDescending(x => x)) && D(plan).Historique.Length == 9 && D(plan).Historique.Any(h => h is { Libelle: "Facture du dépôt", Rubrique: "Éditions", Origine: "Édition pour ZEIT, demande D2624700012" }),
            $"l'historique : {D(plan).Historique.Length} pièces datées, la plus récente en tête, chacune avec ce qui la situe");
        var fautifs = Textes(D(plan)).Where(t => t != Numero && interdits.Contains(t)).Distinct().ToArray();
        Exiger(fautifs.Length == 0, $"aucun texte de la démonstration, arbre ouvert{(fautifs.Length > 0 ? " ; trouvés : " + string.Join(" | ", fautifs) : "")}");
        Exiger(serveur.Documents.Count == 0, "aucun fichier lu tant qu'aucune pièce n'est ouverte");

        // ---- 2. UN VRAI DOCUMENT, LU AU CLIC, UNE FOIS.
        serveur.RetenueDocument = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Agir(plan, "historiqueOuvrir", Ligne(plan, "Facture du dépôt").Id);
        Exiger(D(plan).Apercu?.Apercu is { Pdf: false, Document.Etat: "lecture", Feuilles.Length: 0, Refus: { Detacher: not null, Sauvegarder: not null } }, "le fichier se lit : l'aperçu le dit, sans feuille à la place");
        serveur.RetenueDocument.SetResult();
        serveur.RetenueDocument = null;
        plan.LectureDuDocument.GetAwaiter().GetResult();
        var facture = D(plan).Apercu!.Apercu!;
        Exiger(facture is { Pdf: true, Document: null, Kbis: null, Feuilles.Length: 0, Extension: "PDF", Pages: 1, Origine: "Édition pour ZEIT, demande D2624700012", Refus: { Detacher: null, Sauvegarder: null, Imprimer: null, EnvoiMail: null } }
               && facture.Fichier.StartsWith($"https://{DocumentsDuGreffe.Hote}/", StringComparison.Ordinal) && File.ReadAllBytes(Path.Combine(DocumentsDuGreffe.Dossier(), facture.Fichier.Split('/')[^1])).SequenceEqual(Pdf),
            $"le PDF du serveur, à son adresse dans la page ; détacher, télécharger, imprimer et envoyer s'ouvrent");
        Agir(plan, "sauvegarder");
        Exiger(File.Exists(copie) && File.ReadAllBytes(copie).SequenceEqual(Pdf) && propose == "2022B00004 - Facture du dépôt.pdf" && D(plan).Apercu!.Apercu!.Message.StartsWith("Enregistré", StringComparison.Ordinal),
            $"télécharger : le vrai fichier, au nom de la pièce (« {propose} »)");
        Cliquer(plan, "Procès-verbal d'assemblée");
        Exiger(Cliquer(plan, "Facture du dépôt").Fichier == facture.Fichier && serveur.Documents.Count == 1, "rouverte, la pièce montre le fichier déjà lu");

        // ---- 3. CE QUI NE S'AFFICHE PAS LE DIT.
        var conserve = Cliquer(plan, "Procès-verbal d'assemblée");
        Exiger(conserve is { Pdf: false, Feuilles.Length: 0, Document: { Etat: "absent", Bouton: null }, Pages: 10, Date: "11/06/2025", Refus: { Detacher: not null, Sauvegarder: not null } } && conserve.Document!.Texte.Contains("RigV3.Transfert pieces", StringComparison.Ordinal),
            $"un acte numérisé dans VidiGED : « {conserve.Document?.Texte} »");
        Agir(plan, "detacher");
        Exiger(D(plan).Apercu!.Apercu!.Message == conserve.Refus!.Detacher, "détacher, demandé autrement que par son bouton grisé, ne sort aucune fenêtre et dit pourquoi");
        Exiger(Cliquer(plan, "Compte de résultat") is { Extension: "NON NUMÉRISÉ", Pages: 0, Document: { Etat: "absent", Titre: "Pièce pas encore numérisée" } }
               && Cliquer(plan, "Courrier relatif à la clôture").Document is { Etat: "absent", Titre: "Fichier absent" } && serveur.Documents.Count == 1,
            "pas encore numérisée, fichier absent de la base : chacune dit son cas, rien n'est demandé au serveur");
        var word = Cliquer(plan, "Certificat de dépôt des comptes");
        Agir(plan, "documentOuvrir");
        Exiger(word.Document is { Etat: "externe", Titre: "Document Word", Bouton: not null } && ouverts is [var chemin] && File.ReadAllBytes(chemin).SequenceEqual(Word) && word.Refus!.Sauvegarder is null,
            "un Word ne s'ouvre qu'au bouton, dans son logiciel ; il se télécharge");
        ouverts.Clear();
        Cliquer(plan, "Visualiser le bodacc");
        Agir(plan, "documentOuvrir");
        Cliquer(plan, "Annonce piégée");
        Agir(plan, "documentOuvrir");
        Exiger(ouverts.SequenceEqual(["https://www.bodacc.fr/annonce/detail-annonce/A/1"]), "l'annonce s'ouvre sur son site ; une adresse qui n'est pas celle d'un site ne s'ouvre pas");
        var panne = Cliquer(plan, "Lettre en panne");
        serveur.EnPanne = false;
        Agir(plan, "documentOuvrir");
        plan.LectureDuDocument.GetAwaiter().GetResult();
        Exiger(panne.Document is { Etat: "panne", Bouton: "Réessayer" } && D(plan).Apercu!.Apercu!.Pdf, $"un fichier que le serveur ne rend pas : « {panne.Document?.Texte} », puis relu");

        // ---- 4. CE QUE L'AGENT A FAIT DANS L'ARBRE SUIT LA PIÈCE, PAS SON RANG.
        LigneArbreVue Acte(int pages) => Lignes(plan).Single(l => l.Pages == pages && l.Icone != "dossier");
        Agir(plan, "arbreMenu", new { id = Acte(10).Id, clientX = 1.0, clientY = 1.0 });
        Exiger(plan.Vue().MenuNoeud is { Refus: { Imprimer: not null, EnvoiMail: not null, Detacher: not null } }, "le menu d'un acte conservé ailleurs : ouvrir, imprimer et envoyer grisés, avec leur raison");
        Agir(plan, "menuSupprimer");
        Agir(plan, "arbreRenommer", new { id = Acte(11).Id, texte = "PV du conseil", clientX = 0.0, clientY = 0.0 });
        Agir(plan, "arbreMenu", new { id = Ligne(plan, "Actes du dépôt n°A2026/008570").Id, clientX = 1.0, clientY = 1.0 });
        Exiger(plan.Vue().MenuNoeud is { CopieNumero: true, Copie: "A2026/008570" }, "« Copier le n° » lit le numéro d'un dépôt du greffe");
        Agir(plan, "fermerMenu");
        // Rouvert, la page est là avec ce qui a déjà été lu ; l'agent y travaille pendant que la base répond.
        serveur.Recent = true;
        serveur.Retenue = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Agir(plan, "ouvrirNumero", Numero);
        Cliquer(plan, "PV du conseil");
        serveur.Retenue.SetResult();
        serveur.Retenue = null;
        plan.LectureDuDossier.GetAwaiter().GetResult();
        Exiger(D(plan).Apercu?.Apercu is { Pages: 11 } && Lignes(plan).Count(l => l.Pages == 3) == 1, "relu pendant la session : la nouvelle pièce entre, celle que l'agent regarde reste ouverte");
        var demain = Session();
        demain.LectureDuDossier.GetAwaiter().GetResult();
        var apres = Lignes(demain).Where(l => l.Pages is 3 or 10 or 11).Select(l => $"{l.Pages} {l.Texte}").ToList();
        Exiger(apres.SequenceEqual(["3 Procès-verbal d'assemblée", "11 PV du conseil"]), $"à l'ouverture suivante, un acte au même libellé est passé devant : le supprimé reste supprimé, le renommé garde son nom ({string.Join(" ; ", apres)})");

        // ---- 5. PIÈCES EN PANNE.
        serveur.PiecesEnPanne = true;
        AffairesOuvertes.Oublier();
        var autre = Session();
        Ouvrir(autre);
        Exiger(D(autre) is { Objet: "ZEIT", AvisPieces: { Etat: "panne", Relire: true } avis, Pieces: 1 } && avis.Texte.Contains("ne répond pas", StringComparison.Ordinal), $"pièces en panne : le dossier est là, l'arbre dit pourquoi elles manquent (« {D(autre).AvisPieces?.Texte} »)");
        serveur.PiecesEnPanne = false;
        Ouvrir(autre);
        Exiger(D(autre) is { AvisPieces: null, Pieces: > 5 }, "« Réessayer » les relit");

        foreach (var s in new[] { plan, demain, autre }) s.DisposeAsync().AsTask().GetAwaiter().GetResult();
        File.Delete(copie);
        AffairesOuvertes.Oublier();
    }

    /// <summary>Le dossier 2022B00004, ses pièces et leurs fichiers, aux routes et aux contrats du vrai serveur.</summary>
    private sealed class ServeurDePieces : HttpMessageHandler
    {
        /// <summary>Retient la réponse des pièces, ou celle d'un fichier : la page est lue avant qu'elle arrive.</summary>
        public TaskCompletionSource? Retenue { get; set; }
        public TaskCompletionSource? RetenueDocument { get; set; }
        public bool EnPanne { get; set; } = true;
        public bool PiecesEnPanne { get; set; }
        public bool Recent { get; set; }
        public List<string> Documents { get; } = [];
        /// <summary>« Imprimer » et « Envoyer par mail » (Sortie.cs) : les demandes reçues, la réponse rendue, le droit refusé.</summary>
        public List<(string Route, JsonElement Demande)> Sorties { get; } = [];
        public ResultatGeste Sortie { get; set; } = new(true, "");
        public bool SortieInterdite { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var chemin = requete.RequestUri!.AbsolutePath;
            if (chemin == RoutesEcransMain.Pour(RoutesSortiePieces.Choix, Greffe))
                return SortieInterdite
                    ? new(HttpStatusCode.Forbidden) { Content = new StringContent(JsonSerializer.Serialize(new { motif = "Vous n'êtes pas autorisé à exécuter le processus 'VGED'." })) }
                    : Reponse(new ChoixSortiePieces(["Guichet", "Production"], [new("PIECE", "Une pièce", "Votre pièce", "Bonjour,\nvoici $$LibelleDocument.$$demande.facture.factu_numero_facture", false), new("HTML", "", "Mis en forme", "Bonjour", true)]) { ImpressionSimulee = true });
            if (chemin == RoutesEcransMain.Pour(RoutesSortiePieces.Imprimer, Greffe) || chemin == RoutesEcransMain.Pour(RoutesSortiePieces.Envoyer, Greffe))
            {
                Sorties.Add((chemin, JsonSerializer.Deserialize<JsonElement>(await requete.Content!.ReadAsStringAsync(ct))));
                var reponse = Reponse(Sortie);
                if (!Sortie.Fait) reponse.StatusCode = HttpStatusCode.UnprocessableEntity;
                return reponse;
            }
            if (chemin == RoutesPiecesDossier.Pour(Greffe, "2022B00004"))
            {
                if (Retenue is { } r) await r.Task.WaitAsync(ct);
                return PiecesEnPanne ? EnErreur("La base du greffe 3801 ne répond pas.") : Reponse(new PiecesDemandees(Rubriques(Recent)));
            }
            if (chemin == RoutesDossier.Pour(Greffe, "2022B00004")) return Reponse(new DossierDemande(FauxServeur.Dossier("2022B00004")));
            if (chemin.StartsWith("/ecrans-generes/3801/editions/", StringComparison.Ordinal))
            {
                Documents.Add(chemin);
                if (RetenueDocument is { } d) await d.Task.WaitAsync(ct);
                return chemin.Split('/')[^2] switch
                {
                    "100" => Reponse(new DocumentEdition("facture.pdf", "application/pdf", Pdf)),
                    "101" => Reponse(new DocumentEdition($"certificat-{Environment.ProcessId}.doc", null, Word)),
                    "103" when !EnPanne => Reponse(new DocumentEdition("lettre.pdf", "application/pdf", Pdf)),
                    _ => EnErreur("La base du greffe 3801 ne répond pas."),
                };
            }
            return chemin == "/socle/greffes/3801/editions-attente" ? Reponse(new EditionsAttenteLues("", true, [], 0, null)) : new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage EnErreur(string motif) => new(HttpStatusCode.ServiceUnavailable) { Content = new StringContent(JsonSerializer.Serialize(new { motif })) };

        private static HttpResponseMessage Reponse<T>(T valeur)
            => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(valeur, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json") };
    }
}

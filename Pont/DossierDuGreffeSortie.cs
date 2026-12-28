using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// ============================================================
// « IMPRIMER » ET « ENVOYER PAR MAIL » LES PIÈCES D'UN DOSSIER DU GREFFE (24/12/2026, conv-3132) : une pièce, ou toutes celles d'une rubrique.
//
// Le serveur fait tout (Serveur/Socle/EcransMain/SortiePieces.cs, où sont les sources RIG v2) : cette page choisit l'imprimante, ou le destinataire et le texte. Une
// seule fenêtre, ouverte sur ce que l'agent a touché ; elle lit d'abord ce que le greffe propose. Refusée, elle reste ouverte et dit pourquoi ; faite, elle se
// ferme et la phrase passe sous le document, ou reste dans la fenêtre quand aucun document n'est à l'écran ou qu'une partie n'est pas sortie.
//
// La démonstration garde ses fenêtres simulées (OuvrirImpression, OuvrirEnvoiMail).
// ============================================================

/// <summary>La fenêtre ouverte. <paramref name="Numero"/> change à chaque ouverture et à chaque modèle choisi : la page y recale ses champs.</summary>
/// <param name="Pieces">Les pièces qui ont un fichier ; <paramref name="SansFichier"/> : celles qui n'en ont pas, laissées de côté.</param>
/// <param name="Etat">« lecture » (ce que le greffe propose arrive), « saisie », « envoi » (parti au serveur), « fait » ou « ferme » (rien à faire ici : pas le droit).</param>
/// <param name="Message">Un refus, une panne, ou ce qui a été fait.</param>
public sealed record SortiePiecesVue(int Numero, bool Mail, string Titre, int Pieces, int SansFichier, string Etat, string Message, bool Pret)
{
    public string[] Imprimantes { get; init; } = [];
    public string Imprimante { get; init; } = "";
    public int Exemplaires { get; init; } = 1;
    /// <summary>Comme <see cref="ChoixSortiePieces.ImpressionSimulee"/>.</summary>
    public bool Simulee { get; init; }
    public ModeleCourrielPiece[] Modeles { get; init; } = [];
    public string Modele { get; init; } = "";
    public string Destinataires { get; init; } = "";
    public string Sujet { get; init; } = "";
    public string Corps { get; init; } = "";
    /// <summary>Le modèle est mis en forme : son texte se lit, il ne se change pas.</summary>
    public bool TexteFige { get; init; }
    /// <summary>Une pièce est confidentielle ; <see cref="Accepte"/> : l'agent la laisse partir.</summary>
    public bool Confidentiel { get; init; }
    public bool Accepte { get; init; }
    /// <summary>Comme <see cref="EnvoiMailVue.Reprise"/>.</summary>
    public string? Reprise { get; init; }
}

public sealed partial class SessionPlanTravail
{
    private sealed class SortieDePieces(DossierDuGreffe reel, bool mail, string titre, PieceASortir[] pieces, int sansFichier, bool confidentiel, int numero)
    {
        public DossierDuGreffe Reel { get; } = reel;
        public bool Mail { get; } = mail;
        public string Titre { get; } = titre;
        public PieceASortir[] Pieces { get; } = pieces;
        public int SansFichier { get; } = sansFichier;
        public bool Confidentiel { get; } = confidentiel;
        public int Numero { get; set; } = numero;
        public ChoixSortiePieces? Choix { get; set; }
        public string Etat { get; set; } = "lecture";
        public string Message { get; set; } = "";
        public string Imprimante { get; set; } = "";
        public int Exemplaires { get; set; } = 1;
        public string Destinataires { get; set; } = "";
        public string Sujet { get; set; } = "";
        public string Corps { get; set; } = "";
        public bool Accepte { get; set; }
        public string? Reprise { get; set; }
        public ModeleCourrielPiece? Modele { get; set; }

        public string Contexte => $"{Reel.Affaire.Numero}|{Titre}";
        public bool Pret => Etat == "saisie" && (Mail ? Modele is not null && Destinataires.Trim().Length > 0 && (!Confidentiel || Accepte) : Imprimante.Length > 0);

        public void Prendre(ModeleCourrielPiece? modele) => (Modele, Sujet, Corps) = (modele, modele?.Sujet ?? "", modele?.Corps ?? "");
    }

    /// <summary>Ce qui est gardé d'un courriel commencé (Pont/PlanTravailSaisies.cs) ; un texte absent est celui du modèle.</summary>
    private sealed record EnvoiGarde(string Destinataires, string Modele, string? Sujet, string? Corps);

    private SortieDePieces? Sortie;
    private int SortiesOuvertes;

    /// <summary>Le dernier échange de la fenêtre avec le serveur : un banc l'attend avant de relire la vue.</summary>
    public Task SortieDesPieces { get; private set; } = Task.CompletedTask;

    /// <summary>Le document d'une pièce quand la base du greffe a son fichier ; null sinon.</summary>
    private DocumentLu? FichierAuGreffe(string greffe, NoeudGed n)
        => n.Cle.Length > 0 && DocumentsDesPieces.GetValueOrDefault(greffe + "|" + n.Cle) is { Etat: EtatDocument.Base } d && d is { Edition: not null } or { Numerisee: not null } ? d : null;

    /// <summary>Pourquoi cet élément ne s'imprime ni ne s'envoie d'ici ; null : il sort. Une rubrique sort dès qu'une de ses pièces a un fichier.</summary>
    private string? MotifSansSortie(DossierDuGreffe reel, NoeudGed n, DocumentPiece? document)
        => !n.EstPiece ? PiecesDe(n).Any(p => FichierAuGreffe(reel.Greffe, p) is not null) ? null : "Aucune de ses pièces n'a de fichier dans la base du greffe."
            : FichierAuGreffe(reel.Greffe, n) is not null ? null
            : EstKbisAJour(n) ? "L'extrait n'a pas encore de fichier dans la base du greffe."
            : document is { Etat: "affiche" } || document is null && n.APdf ? "Ce document n'est pas rangé dans la base du greffe ; l'imprimante du lecteur, au-dessus de lui, l'imprime sur ce poste."
            : document is null ? "Cet élément n'a pas de fichier." : $"{document.Titre} : aucun fichier à sortir.";

    /// <summary>Ouvre la fenêtre sur <paramref name="n"/> ; faux sur la démonstration, qui a les siennes.</summary>
    private bool SortirLesPieces(NoeudGed? n, bool mail)
    {
        if (Reel(DossierOuvert?.Numero) is not { } reel) return false;
        MenuNoeud = null;
        // Un autre greffe a pris la session entre l'ouverture du dossier et ce geste : la base n'est plus celle de ses pièces.
        if (n is null || Base() is not (var serveur, var greffe) || greffe != reel.Greffe) return true;
        if (MotifSansSortie(reel, n, DocumentDuGreffe(greffe, n)) is { } motif) { ApercuMessage = motif; return true; }
        List<NoeudGed> visees = n.EstPiece ? [n] : PiecesDe(n);
        var lues = visees.Select(p => (Piece: p, Document: FichierAuGreffe(greffe, p))).Where(x => x.Document is not null).ToList();
        var s = Sortie = new(reel, mail, Libelle(n), [.. lues.Select(x => new PieceASortir(Libelle(x.Piece), x.Document!.Edition, x.Document.Edition is null ? x.Document.Numerisee : null))],
                             visees.Count - lues.Count, lues.Any(x => x.Document!.Confidentiel), ++SortiesOuvertes);
        SortieDesPieces = LireLesChoixAsync(serveur, greffe, s);
        return true;
    }

    private async Task LireLesChoixAsync(ClientServeur serveur, string greffe, SortieDePieces s)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, s.Mail ? "les modèles de courriel" : "les imprimantes du greffe",
            (c, g) => c.LireAsync<ChoixSortiePieces>(RoutesEcransMain.Pour(RoutesSortiePieces.Choix, g) + (EstUneAffaire(s) ? "?affaire=true" : "")));
        Planifier(() =>
        {
            if (lu.Valeur is not { } choix) { (s.Etat, s.Message) = ("ferme", lu.Message ?? "La base du greffe n'a pas répondu."); return; }
            // Un modèle se lit ses variables remplies : ce que l'agent lit est ce qui part.
            string Rempli(string texte) => VariablesCourriel.Remplir(texte, s.Reel.Affaire.Numero, s.Reel.Affaire.Objet, s.Pieces.Select(p => p.Libelle));
            (s.Choix, s.Etat) = (choix with { Modeles = [.. choix.Modeles.Select(m => m with { Sujet = Rempli(m.Sujet), Corps = Rempli(m.Corps) })] }, "saisie");
            if (s.Mail) ReprendreEnvoi(s);
            // L'imprimante de l'agent (SOC-013 CA05), si le greffe la propose.
            else s.Imprimante = choix.Imprimantes.FirstOrDefault(i => i.Equals(Etat.Imprimante, StringComparison.OrdinalIgnoreCase)) ?? "";
        });
    }

    private static bool EstUneAffaire(SortieDePieces s) => s.Reel.Etat == EtatDuGreffe.Judiciaire;

    // ---- Le courriel commencé est gardé ----

    private static void ReprendreEnvoi(SortieDePieces s)
    {
        s.Prendre(s.Choix!.Modeles is [var seul] ? seul : null);
        if (SaisieTenue.Reprendre<EnvoiGarde>(SaisieTenue.EnvoiPieces, s.Contexte) is not var (garde, le)) return;
        if (garde is null) { s.Reprise = SaisieTenue.Illisible(le); return; }
        s.Destinataires = garde.Destinataires;
        s.Prendre(s.Choix.Modeles.FirstOrDefault(m => m.Type == garde.Modele));
        if (s.Modele is not null) (s.Sujet, s.Corps) = (garde.Sujet ?? s.Sujet, garde.Corps ?? s.Corps);
        s.Reprise = $"Votre saisie {SaisieTenue.Du(le)} est revenue, rien n’est parti.";
    }

    private static string? SiChange(string valeur, string? duModele) => valeur == duModele ? null : valeur;

    private static void GarderEnvoi(SortieDePieces s)
        => SaisieTenue.Garder(SaisieTenue.EnvoiPieces, s.Contexte, s.Destinataires.Length > 0 || SiChange(s.Sujet, s.Modele?.Sujet ?? "") is not null || SiChange(s.Corps, s.Modele?.Corps ?? "") is not null
            ? new EnvoiGarde(s.Destinataires, s.Modele?.Type ?? "", SiChange(s.Sujet, s.Modele?.Sujet), SiChange(s.Corps, s.Modele?.Corps)) : null);

    // ---- Les gestes de la fenêtre (Agir, PlanTravailVue.cs) ----

    private void AgirSortie(string geste, JsonElement valeur)
    {
        if (Sortie is not { } s) return;
        if (geste == "sortieFermer") { Sortie = null; return; }
        // Partie, ou finie : ses champs ne changent plus.
        if (s.Etat != "saisie") return;
        switch (geste)
        {
            case "sortieImprimante": s.Imprimante = Texte(valeur); AccueilEtat.MemoriserImprimante(s.Imprimante); Etat.Imprimante = s.Imprimante; return;
            case "sortieExemplaires": if (int.TryParse(Texte(valeur), out var n)) s.Exemplaires = Math.Clamp(n, 1, 99); return;
            case "sortieConfidentiel": s.Accepte = !s.Accepte; return;
            case "sortieLancer": LancerLaSortie(s); return;
            case "sortieRepartir":
                SaisieTenue.Garder<EnvoiGarde>(SaisieTenue.EnvoiPieces, s.Contexte, null);
                (s.Destinataires, s.Reprise, s.Numero) = ("", null, ++SortiesOuvertes);
                s.Prendre(s.Choix!.Modeles is [var seul] ? seul : null);
                return;
            case "sortieDestinataires": s.Destinataires = Texte(valeur); break;
            case "sortieModele": s.Prendre(s.Choix!.Modeles.FirstOrDefault(m => m.Type == Texte(valeur))); s.Numero = ++SortiesOuvertes; break;
            case "sortieSujet": s.Sujet = Texte(valeur); break;
            case "sortieCorps": s.Corps = Texte(valeur); break;
        }
        GarderEnvoi(s);
    }

    private void LancerLaSortie(SortieDePieces s)
    {
        if (!s.Pret || Base() is not (var serveur, var greffe) || greffe != s.Reel.Greffe) return;
        (s.Etat, s.Message) = ("envoi", "");
        var (objet, affaire) = ($"{s.Titre} ({s.Reel.Affaire.Numero})", EstUneAffaire(s));
        SortieDesPieces = s.Mail
            ? SortirAsync(serveur, greffe, s, RoutesSortiePieces.Envoyer, new EnvoiPieces(objet, s.Pieces, s.Destinataires, s.Modele!.Type, SiChange(s.Sujet, s.Modele.Sujet) ?? "",
                                                                                         s.Modele.Html ? "" : SiChange(s.Corps, s.Modele.Corps) ?? "", affaire,
                                                                                         s.Reel.Affaire.Numero, s.Reel.Affaire.Objet))
            : SortirAsync(serveur, greffe, s, RoutesSortiePieces.Imprimer, new ImpressionPieces(objet, s.Pieces, s.Imprimante, s.Exemplaires, affaire));
    }

    private async Task SortirAsync<T>(ClientServeur serveur, string greffe, SortieDePieces s, string route, T demande)
    {
        var lu = await EnvoyerAuGreffeAsync(serveur, greffe, s.Mail ? "l'envoi par mail" : "l'impression", RoutesEcransMain.Pour(route, greffe), demande);
        // Une réponse perdue ne dit pas si le geste est fait : l'agent regarde avant de recommencer.
        var resultat = lu.Valeur ?? new ResultatGeste(false, (lu.Message ?? "Le serveur du greffe n'a pas répondu.") + (lu.Mode == "erreur" ? " Vérifiez dans « Documents produits » avant de recommencer." : ""));
        if (resultat.Fait && s.Mail) SaisieTenue.Garder<EnvoiGarde>(SaisieTenue.EnvoiPieces, s.Contexte, null, toutDeSuite: true);
        Planifier(() =>
        {
            (s.Etat, s.Message) = (resultat.Fait ? "fait" : "saisie", resultat.Message);
            var sousLeDocument = GuideVisible && ApercuNoeud is not null && DossierOuvert?.Numero == s.Reel.Affaire.Numero;
            if (!resultat.Fait || !sousLeDocument || resultat.Avertissement && ReferenceEquals(Sortie, s)) return;
            ApercuMessage = resultat.Message;
            if (ReferenceEquals(Sortie, s)) Sortie = null;
        });
    }

    /// <summary>La fenêtre, pour la page : null fermée, ou quand son dossier n'est plus celui qui est ouvert.</summary>
    private SortiePiecesVue? VueSortie()
        => Sortie is { } s && DossierOuvert?.Numero == s.Reel.Affaire.Numero
            ? new SortiePiecesVue(s.Numero, s.Mail, s.Titre, s.Pieces.Length, s.SansFichier, s.Etat, s.Message, s.Pret)
            {
                Imprimantes = s.Choix?.Imprimantes ?? [], Imprimante = s.Imprimante, Exemplaires = s.Exemplaires, Simulee = s.Choix is { ImpressionSimulee: true }, Modeles = s.Choix?.Modeles ?? [], Modele = s.Modele?.Type ?? "",
                Destinataires = s.Destinataires, Sujet = s.Sujet, Corps = s.Corps, TexteFige = s.Modele is { Html: true }, Confidentiel = s.Confidentiel, Accepte = s.Accepte, Reprise = s.Reprise,
            }
            : null;
}

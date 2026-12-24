using System.IO;
using System.Text.Json;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// ============================================================
// LES VRAIES PIÈCES D'UN DOSSIER DU GREFFE DANS SA PAGE (plan-000b8029, lot 5, 17/12/2026).
//
// L'arbre, l'historique (qui s'en déduit, PlanTravailVue.VueHistorique) et l'aperçu montrent ce que la base a rendu
// (Serveur/Socle/EcransMain/LecturePiecesDossier.cs). Les pièces se lisent en même temps que le dossier ; la page est déjà là, elles la
// rejoignent sans déranger ce que l'agent y fait. Un fichier n'est lu qu'au clic sur sa pièce, une fois. Quand il n'y en a pas, l'aperçu
// dit lequel manque et pourquoi : jamais un autre document, jamais un texte de la démonstration.
//
// Chaque élément garde l'identité de sa ligne dans la base (NoeudGed.Cle) : ce que l'agent supprime, renomme ou ajoute dans l'arbre
// le suit d'une ouverture à l'autre (PersistanceGed).
// ============================================================

public sealed partial class SessionPlanTravail
{
    /// <summary>Les pièces lues d'un dossier ; <paramref name="Rubriques"/> null tant qu'elles ne le sont pas.</summary>
    /// <param name="Panne">Pourquoi la dernière lecture a échoué ; vide sinon.</param>
    private sealed record PiecesDuGreffe(ElementLu[]? Rubriques, string Panne = "");

    private readonly Dictionary<string, PiecesDuGreffe> PiecesLues = new(StringComparer.Ordinal);

    /// <summary>Les pièces des dossiers ouverts pendant la session, par greffe et identité : où est leur document.</summary>
    private readonly Dictionary<string, DocumentLu> DocumentsDesPieces = new(StringComparer.Ordinal);

    /// <summary>Un fichier demandé au serveur : où il en est, et où il est sur le disque.</summary>
    private sealed record FichierDemande(DocumentPiece Document, string Chemin = "");

    private readonly Dictionary<string, FichierDemande> FichiersDemandes = new(StringComparer.Ordinal);

    /// <summary>La dernière lecture d'un fichier partie vers la base : un banc l'attend avant de relire la vue.</summary>
    public Task LectureDuDocument { get; private set; } = Task.CompletedTask;

    /// <summary>Ouvre un fichier ou une adresse dans le logiciel que Windows lui associe ; un banc y met le sien.</summary>
    public Action<string> OuvrirDansSonLogiciel { get; init; } = EcranGenere.OuvrirParWindows;

    /// <summary>Où enregistrer le document, à partir du nom proposé ; null si l'agent renonce. Un banc y met le sien.</summary>
    public Func<string, string?> ChoisirDestination { get; init; } = nom =>
    {
        var choix = new Microsoft.Win32.SaveFileDialog { FileName = nom, Filter = $"Document|*{Path.GetExtension(nom)}|Tous les fichiers|*.*", OverwritePrompt = true };
        return choix.ShowDialog() == true ? choix.FileName : null;
    };

    // ================= Lire =================

    private async Task LirePiecesAsync(ClientServeur serveur, string greffe, string numero)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les pièces de ce dossier", (s, g) => s.LireAsync<PiecesDemandees>(RoutesPiecesDossier.Pour(g, numero)));
        Planifier(() => PoserPieces(greffe, numero, lu));
    }

    private void PoserPieces(string greffe, string numero, LectureEcranMain<PiecesDemandees> lu)
    {
        var cle = greffe + "|" + numero;
        var avant = PiecesLues.GetValueOrDefault(cle)?.Rubriques;
        var apres = lu.DuServeur ? lu.Valeur!.Rubriques : avant;
        PiecesLues[cle] = new(apres, lu.DuServeur ? "" : lu.Message ?? "La base du greffe n'a pas répondu.");
        // Les mêmes pièces qu'avant : rien ne bouge sous les yeux de l'agent.
        if (JsonSerializer.Serialize(avant) == JsonSerializer.Serialize(apres)) return;
        foreach (var piece in (apres ?? []).SelectMany(Pieces)) DocumentsDesPieces[greffe + "|" + piece.Cle] = piece.Document!;
        if (AffaireChargee is { } d && d.Numero == numero && Reel(numero) is { Etat: EtatDuGreffe.Lu } reel && reel.Greffe == greffe) RemonterArbre(d);

        static IEnumerable<ElementLu> Pieces(ElementLu e) => e.Document is not null ? [e] : e.Elements.SelectMany(Pieces);
    }

    /// <summary>L'arbre repris avec ce qui vient d'être lu : ce que l'agent a choisi, ouvert ou est en train de renommer y reste.</summary>
    private void RemonterArbre(Dossier d)
    {
        var anciens = PersistanceGed.Chemins(Arbre, AjoutsArbre);
        var (choisi, ouvert, ferme, renomme, menu) = (NoeudSelectionne, ApercuNoeud, DocumentFerme, NoeudRenomme, MenuNoeud);
        var (donnees, guide, message) = (DonneesVisible, GuideVisible, ApercuMessage);
        MonterArbre(d);
        var parChemin = PersistanceGed.Chemins(Arbre, AjoutsArbre).ToDictionary(c => c.Value, c => c.Key, StringComparer.Ordinal);
        // Un élément hors de l'arbre (un courrier écrit pour l'affaire) reste lui-même.
        NoeudGed? Suivre(NoeudGed? n) => n is not null && anciens.TryGetValue(n, out var chemin) ? parChemin.GetValueOrDefault(chemin) : n;
        (NoeudSelectionne, ApercuNoeud, DocumentFerme, NoeudRenomme, MenuNoeud) = (Suivre(choisi), Suivre(ouvert), Suivre(ferme), Suivre(renomme), Suivre(menu));
        (DonneesVisible, GuideVisible, ApercuMessage) = (donnees, guide && ApercuNoeud is not null, message);
        if (Choix?.Noeud is { } touche) Choix = Choix with { Noeud = Suivre(touche) ?? touche };
    }

    /// <summary>Ce que la page dit des pièces tant qu'elles ne sont pas là.</summary>
    private AvisDossierVue? AvisDesPieces(DossierDuGreffe? reel)
    {
        if (reel is not { Etat: EtatDuGreffe.Lu }) return null;
        var pieces = PiecesLues.GetValueOrDefault(reel.Greffe + "|" + reel.Affaire.Numero);
        return pieces is null ? new("lecture", "Pièces du dossier", "Lecture des pièces dans la base du greffe…", false)
            : pieces.Panne.Length > 0 ? new("panne", pieces.Rubriques is null ? "Pièces non lues" : "Pièces lues plus tôt", pieces.Panne, true) : null;
    }

    // ================= L'arbre =================

    /// <summary>Les pièces lues, rangées sous « Dossier RCS » après l'extrait et les fiches. Une rubrique qui a déjà sa fiche (« Dépôts d'actes »)
    /// la garde en tête.</summary>
    private NoeudGed AvecSesPieces(DossierDuGreffe reel, NoeudGed racine)
    {
        if (reel.Etat != EtatDuGreffe.Lu || PiecesLues.GetValueOrDefault(reel.Greffe + "|" + reel.Affaire.Numero)?.Rubriques is not { } rubriques) return racine;
        var deja = racine.Enfants.SelectMany(domaine => domaine.Enfants).Where(n => !n.EstPiece && !n.EstFiche).ToDictionary(n => n.Libelle, StringComparer.Ordinal);
        NoeudGed[] lues = [.. rubriques.Select(r => Noeud(r) is var n && deja.TryGetValue(r.Libelle, out var fiches) ? n with { Enfants = [.. fiches.Enfants, .. n.Enfants] } : n)];
        return racine with
        {
            Enfants = [.. racine.Enfants.Select((domaine, i) => i > 0 ? domaine
                : domaine with { Enfants = [.. domaine.Enfants.Where(n => rubriques.All(r => r.Libelle != n.Libelle)), .. lues] })],
        };

        static NoeudGed Noeud(ElementLu e) => e.Document is { } d
            ? new NoeudGed(e.Libelle, "piece", Jour(e.Date), d.Pages ?? 0, NatureDuFichier(d), e.Origine, "", []) { Cle = e.Cle }
            : new NoeudGed(e.Libelle, "sous-dossier", Jour(e.Date), 0, "", "", "", [.. e.Elements.Select(Noeud)]) { Cle = e.Cle };
    }

    /// <summary>Ce que l'aperçu écrit à la place du format : « PDF », « DOC », ou pourquoi il n'y en a pas.</summary>
    private static string NatureDuFichier(DocumentLu d) => d.Etat switch
    {
        EtatDocument.NonNumerise => "NON NUMÉRISÉ",
        EtatDocument.NonNumerisable => "NON NUMÉRISABLE",
        EtatDocument.Web => "BODACC",
        _ => d.Extension.Length > 0 ? d.Extension.ToUpperInvariant() : "DOCUMENT",
    };

    // ================= Le document =================

    /// <summary>Où en est le document d'un élément de l'arbre ; null pour l'extrait Kbis, une pièce jointe par l'agent (son fichier est sur le
    /// poste) et une décision ou un événement judiciaire (leur texte), qui se montrent eux-mêmes. Un courrier écrit depuis la barre a sa clé : son
    /// document est celui de son édition (PlanTravailActions.cs).</summary>
    private DocumentPiece? DocumentDuGreffe(string greffe, NoeudGed n)
    {
        if (n.Cle.Length == 0)
            return EstKbisAJour(n) || n.APdf || n.Apercu.Length > 0 ? null : new("absent", "Élément ajouté à la main", "Aucun fichier n'y est joint.");
        if (FichiersDemandes.TryGetValue(greffe + "|" + n.Cle, out var demande)) return demande.Document;
        return DocumentsDesPieces.GetValueOrDefault(greffe + "|" + n.Cle)?.Etat switch
        {
            EtatDocument.Base => EnLecture,
            EtatDocument.VidiGed => new("absent", "Pièce numérisée non reprise", "Son fichier n'est pas encore dans la GED de RIG V3 : il a été numérisé par RIG v2 et n'a pas été repris (RigV3.Transfert pieces)."),
            EtatDocument.NonNumerise => new("absent", "Pièce pas encore numérisée", "La base du greffe n'a aucun document pour cette pièce."),
            EtatDocument.NonNumerisable => new("absent", "Pièce sans document", "Le greffe l'a déclarée non numérisable."),
            EtatDocument.Web => new("web", "Annonce publiée au BODACC", "Elle se lit sur le site du BODACC.", Bouton: "Ouvrir l'annonce"),
            _ => new("absent", "Fichier absent", "La base du greffe connaît ce document, mais son fichier n'y est pas."),
        };
    }

    private static readonly DocumentPiece EnLecture = new("lecture", "Lecture du document…", "Son fichier arrive de la base du greffe.");

    /// <summary>Fait lire le fichier de cette pièce s'il est dans la base et ne l'a pas encore été.</summary>
    private void LireLeDocument(NoeudGed n)
    {
        if (n.Cle.Length == 0 || Base() is not (var serveur, var greffe)) return;
        var cle = greffe + "|" + n.Cle;
        // Une edition par son id ; une piece numerisee par RIG v2, reprise dans la GED de RIG V3, par son GUID (lot 1 du plan-e7d4ca9f).
        if (DocumentsDesPieces.GetValueOrDefault(cle) is not { Etat: EtatDocument.Base } document || document is { Edition: null, Numerisee: null }
            || FichiersDemandes.GetValueOrDefault(cle) is { Document.Etat: not "panne" }) return;
        FichiersDemandes[cle] = new(EnLecture);
        LectureDuDocument = LireLeDocumentAsync(serveur, greffe, cle, document.Edition, document.Numerisee);
    }

    private async Task LireLeDocumentAsync(ClientServeur serveur, string greffe, string cle, int? edition, Guid? numerisee)
    {
        FichierDemande lu;
        try
        {
            var surLePoste = "";
            var vue = edition is { } id ? await EcranGenere.OuvrirEditionAsync(serveur, greffe, id, chemin => surLePoste = chemin)
                                        : await EcranGenere.OuvrirPieceNumeriseeAsync(serveur, greffe, numerisee!.Value, chemin => surLePoste = chemin);
            lu = vue switch
            {
                { Mode: "word" } => new(new("externe", NomDuFormat(surLePoste), "Il ne s'affiche pas dans cette page.", Bouton: "Ouvrir dans son logiciel"), surLePoste),
                { Document: { Pages: [var contenu, ..] } document } => await PoserLeFichierAsync(contenu, document.Type),
                _ => new(new("panne", "Document non ouvert", vue.Message ?? "Le serveur n'a pas rendu ce document.", Bouton: "Réessayer")),
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            lu = new(new("panne", "Document non ouvert", $"Il ne s'écrit pas sur ce poste, peut-être parce qu'un logiciel l'a déjà ouvert ({e.Message}).", Bouton: "Réessayer"));
        }
        Planifier(() => PoserLeDocument(cle, lu));
    }

    /// <summary>Un PDF ou une image s'affiche dans la page ; un TIFF, que le lecteur de la page n'a pas, s'ouvre dans son logiciel.</summary>
    private static async Task<FichierDemande> PoserLeFichierAsync(byte[] contenu, string type)
    {
        var extension = type switch { "application/pdf" => "pdf", "image/tiff" => "tif", "image/jpeg" => "jpg", _ => type[(type.IndexOf('/') + 1)..] };
        var (chemin, adresse) = await DocumentsDuGreffe.EcrireAsync(contenu, extension);
        return extension == "tif"
            ? new(new("externe", NomDuFormat(chemin), "Il ne s'affiche pas dans cette page.", Bouton: "Ouvrir dans son logiciel"), chemin)
            : new(new("affiche", "", "", adresse), chemin);
    }

    private static string NomDuFormat(string chemin) => Path.GetExtension(chemin).ToLowerInvariant() switch
    {
        ".doc" or ".docx" or ".rtf" => "Document Word",
        ".tif" => "Image TIFF",
        "" => "Document",
        var autre => $"Document {autre}",
    };

    private void PoserLeDocument(string cle, FichierDemande lu)
    {
        FichiersDemandes[cle] = lu;
        bool EstLui(NoeudGed? n) => n is { Cle.Length: > 0 } && cle.EndsWith("|" + n.Cle, StringComparison.Ordinal);
        foreach (var f in FenetresDetachees)
            if (Partage!.Emplacement(f.Rang) is { } sortie && EstLui(sortie.Piece)) sortie.Prevenir();
        if (!EstLui(ADetacher)) return;
        ADetacher = null;
        if (EstLui(ApercuNoeud) && lu.Document.Etat == "affiche") DetacherDocument();
    }

    // ================= Les gestes =================

    /// <summary>La pièce à sortir dans sa fenêtre dès que son fichier est lu (« Ouvrir dans une fenêtre » du menu).</summary>
    private NoeudGed? ADetacher;

    private bool DetacherQuandLu(NoeudGed n)
    {
        if (Reel(DossierOuvert?.Numero) is not { } reel || DocumentDuGreffe(reel.Greffe, n)?.Etat != "lecture") return false;
        ADetacher = n;
        return true;
    }

    /// <summary>Sur un dossier du greffe, seul un document qui se montre sort dans sa fenêtre ; sinon la page dit pourquoi.</summary>
    private bool DetachementRefuse()
    {
        if (ApercuNoeud is null || RefusDuGreffe(ApercuNoeud)?.Detacher is not { } raison) return false;
        ApercuMessage = raison;
        return true;
    }

    /// <summary>Les gestes qu'un élément d'un dossier du greffe n'a pas, et pourquoi : imprimer et envoyer passent par les imprimantes et les
    /// demandes du greffe, que la page n'écrit pas encore ; détacher et télécharger veulent un document. Null sur la démonstration.</summary>
    private RefusGestesVue? RefusDuGreffe(NoeudGed n)
    {
        if (Reel(DossierOuvert?.Numero) is not { } reel) return null;
        var document = DocumentDuGreffe(reel.Greffe, n);
        var (kbis, affiche) = (EstKbisAJour(n), document is null or { Etat: "affiche" });
        // Au menu, une pièce pas encore ouverte : son fichier se lira.
        var sansDocument = affiche || document!.Etat == "lecture" && MenuNoeud is not null ? null
            : document!.Etat == "lecture" ? "Le document est en cours de lecture." : $"{document.Titre} : rien à montrer dans une fenêtre.";
        return new RefusGestesVue(
            Imprimer: "L'impression sur les imprimantes du greffe n'est pas encore branchée" + (affiche && !kbis && n.EstPiece ? " ; l'imprimante du lecteur, au-dessus du document, l'imprime sur ce poste." : "."),
            Detacher: sansDocument,
            Sauvegarder: CheminDuFichier(n) is not null ? null : kbis ? "L'extrait n'a pas encore de fichier à télécharger." : document is null ? "Cet élément n'a pas de fichier." : $"{document.Titre} : aucun fichier à télécharger.",
            EnvoiMail: "L'envoi par mail n'est pas encore branché sur les dossiers du greffe.");
    }

    /// <summary>Le fichier de cette pièce sur le poste : lu dans la base, ou joint par l'agent ; null si elle n'en a pas.</summary>
    private string? CheminDuFichier(NoeudGed n)
    {
        if (n.Cle.Length > 0) return Base() is (_, var greffe) && FichiersDemandes.GetValueOrDefault(greffe + "|" + n.Cle) is { Chemin.Length: > 0 } lu ? lu.Chemin : null;
        var hote = $"https://{PiecesJointes.Hote}/";
        return n.Fichier.StartsWith(hote, StringComparison.Ordinal)
            ? Path.Combine([AccueilEtat.DossierPiecesJointes, .. n.Fichier[hote.Length..].Split('/').Select(Uri.UnescapeDataString)]) : null;
    }

    /// <summary>« Télécharger » sur un dossier du greffe : le vrai fichier, là où l'agent le demande. Faux s'il n'y en a pas.</summary>
    private bool EnregistrerLeDocument()
    {
        if (Reel(DossierOuvert?.Numero) is not { } reel || ApercuNoeud is not { } n || CheminDuFichier(n) is not { } chemin) return false;
        var nom = string.Concat($"{reel.Affaire.Numero} - {Libelle(n)}".Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim();
        if (ChoisirDestination(nom + Path.GetExtension(chemin)) is not { } destination) return true;
        try
        {
            File.Copy(chemin, destination, overwrite: true);
            ApercuMessage = $"Enregistré : {destination}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ApercuMessage = $"Non enregistré : {e.Message}"; }
        return true;
    }

    /// <summary>Le bouton de l'aperçu d'une pièce du greffe : ouvrir un Word dans son logiciel, l'annonce sur son site, ou relire après une panne.</summary>
    private void OuvrirLeDocumentAilleurs()
    {
        if (Reel(DossierOuvert?.Numero) is not { } reel || ApercuNoeud is not { } n || DocumentDuGreffe(reel.Greffe, n) is not { } document) return;
        if (document.Etat == "panne") LireLeDocument(n);
        else if (document.Etat == "externe" && CheminDuFichier(n) is { } chemin) OuvrirDansSonLogiciel(chemin);
        // Une adresse lue dans la base : un site, jamais un programme ni un fichier.
        else if (document.Etat == "web" && Uri.TryCreate(DocumentsDesPieces[reel.Greffe + "|" + n.Cle].Adresse, UriKind.Absolute, out var site)
                 && (site.Scheme == Uri.UriSchemeHttps || site.Scheme == Uri.UriSchemeHttp)) OuvrirDansSonLogiciel(site.AbsoluteUri);
    }
}

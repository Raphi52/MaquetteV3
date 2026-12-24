using System.IO;
using System.Net.Http;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>
/// Un document de la GED judiciaire, tel que l'affiche web/src/ecrans/EcranGedJud.tsx (DocGed) : les dates en aaaa-mm-jj.
/// Decision = le libelle du document ; Instance = le numero de l'entite qui le porte ; DateDecision / DatePrevue = celles de la
/// premiere decision liee ; NbLies = les decisions liees (VIDIGED_DJ) ; Statut = la teinte de son etat.
/// </summary>
public sealed record DocumentGedVue(string Id, string Decision, string Minute, string Instance, string TypeEntite, string Nature,
    string? DateDecision, string DatePrevue, int NbLies, string Etat, string CodeEtat, string Statut, string Dossier,
    string? Reception, string Commentaire, string MotifRejet, string[] Historiques,
    string? Document = null, bool DansVidiged = false, string CodeTypeEntite = "", int? IdEntite = null, string CodeNature = "");

/// <summary>Les destinataires proposes par la diffusion (lot 21 du plan-9ec7f16d), d'ou ils viennent et le motif d'une panne.</summary>
public sealed record VueDestinatairesGed(DestinataireProposeGed[] Destinataires, string Mode, string? Message);

/// <summary>Les types de copie conforme de la diffusion, d'ou ils viennent et le motif d'une panne.</summary>
public sealed record VueCopiesConformesGed(CopieConformeGed[] Types, string Mode, string? Message);

/// <summary>Les modeles de courriel de la diffusion (lot 15, SED-010), d'ou ils viennent et le motif d'une panne.</summary>
public sealed record VueModelesGed(ModeleCourrielGed[] Modeles, string Mode, string? Message);

/// <summary>Les decisions liables d'un document (lot 15, SED-010) : d'ou elles viennent (Pont/LectureEcranMain.cs) et le motif d'une panne.</summary>
public sealed record VueDecisionsGed(string Mode, string? Message, DecisionsDuDocument? Decisions);

/// <summary>Ce que l'ecran affiche, et d'ou viennent les lignes (Pont/LectureEcranMain.cs). Mode « demo » : aucune ligne, l'ecran
/// garde sa demonstration, marquee « exemple ».</summary>
public sealed record VueGedJud(DocumentGedVue[] Lignes, int Total, string Mode, string? Message);

/// <summary>Un etat de la liste « Etat » du document (code, libelle).</summary>
public sealed record EtatGed(string Code, string Libelle);

/// <summary>Les etats proposes, d'ou ils viennent et le motif d'une panne.</summary>
public sealed record VueEtatsGed(EtatGed[] Etats, string Mode, string? Message);

/// <summary>
/// L'entree de l'ecran « GED judiciaire » (web/src/ecrans/EcranGedJud.tsx). Plan « RIG v3 100 % fonctionnel », lot 11
/// (27/11/2026), sur la marche du lot 17 (Pont/LectureEcranMain.cs).
///
/// Branche au serveur, l'ecran montre les documents de la GED judiciaire du greffe (Serveur/Socle/EcransMain/LectureGedJud.cs :
/// VIDIGED_INDEX, la recherche de OPE_RECHERCHE_DOC de RIG v2). SANS serveur : aucune ligne, mode « demo » -- la demonstration
/// reste celle de l'ecran (ses documents etaient deja dans EcranGedJud.tsx, sans pont), marquee « exemple ». En panne : le
/// motif et aucune ligne.
/// L'etat a la teinte de RIG v2 : un rejete en rouge (OPE_RESULTAT_TREEVIEW.cs:60-61), en attente en orange, valide en vert.
/// L'historique (PROC_GED_HISTORIQUE, VIDIGED_HISTO) n'est pas relu : la liste est vide.
/// </summary>
public static class EcranGedJud
{
    [JSInvokable("EcranGedJud.Documents")]
    public static Task<VueGedJud> Documents() => DocumentsAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    /// <summary>Les documents du greffe <paramref name="greffe"/> (null serveur : la demonstration de l'ecran).</summary>
    public static async Task<VueGedJud> DocumentsAsync(ClientServeur? serveur, string? greffe)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les documents de la GED judiciaire", (s, g) =>
            s.LireAsync<DocumentsGedLus>(RoutesEcransMain.Pour(RoutesGedJud.Documents, g)));
        if (lu.Valeur is not { } v) return new VueGedJud([], 0, lu.Mode, lu.Message);
        return new VueGedJud([.. v.Lignes.Select(Vue)], v.Total, lu.Mode, null);
    }

    /// <summary>
    /// « Modifier le document » de RIG v2 (PROC_GED_MODIF) : l'etat <paramref name="etat"/> (code de la liste ETAT), le motif de rejet
    /// (exige pour « R ») et le commentaire du document <paramref name="id"/>, ecrits par le serveur avec la trace VIDIGED_HISTO
    /// (Serveur/Socle/EcransMain/EcritureGedJud.cs). Sans serveur : rien n'est ecrit, « Démonstration ». Lot 8 du plan « parcours
    /// complet », 28/11/2026.
    /// </summary>
    [JSInvokable("EcranGedJud.Modifier")]
    public static Task<ResultatGeste> Modifier(string id, string etat, string motif, string commentaire, string nature)
        => ModifierAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id, etat, motif, commentaire, nature);

    /// <summary><paramref name="nature"/> : le code de la liste « Nature doc GED » (lot 15, SED-010 : classer) ; vide = inchangee.</summary>
    public static async Task<ResultatGeste> ModifierAsync(ClientServeur? serveur, string? greffe, string id, string etat, string motif, string commentaire,
                                                          string nature = "")
    {
        if (serveur is null || greffe is null)
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        var valeurs = new Dictionary<string, string>
        {
            [GesteEcran.Cle(ModificationDocumentGed.SectionEtat, ModificationDocumentGed.Etat)] = etat,
            [GesteEcran.Cle(ModificationDocumentGed.SectionEtat, ModificationDocumentGed.MotifRejet)] = motif,
            [GesteEcran.Cle(ModificationDocumentGed.SectionCommentaire, ModificationDocumentGed.Commentaire)] = commentaire,
            [GesteEcran.Cle(ModificationDocumentGed.SectionNature, ModificationDocumentGed.Nature)] = nature,
        };
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(ModificationDocumentGed.Modifier, greffe),
            new GesteEcran(TypeGeste.Enregistrer, [id], valeurs));
    }

    /// <summary>Les etats de la liste « Etat » de « Modifier le document » (VIDIGED_PARAMETRAGE, type ETAT). Sans serveur : aucun (la
    /// demonstration n'a pas de geste).</summary>
    [JSInvokable("EcranGedJud.Etats")]
    public static Task<VueEtatsGed> Etats() => EtatsAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    public static async Task<VueEtatsGed> EtatsAsync(ClientServeur? serveur, string? greffe)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les états des documents", (s, g) =>
            s.LireAsync<EtatGedLu[]>(RoutesEcransMain.Pour(ModificationDocumentGed.Etats, g)));
        return new VueEtatsGed([.. (lu.Valeur ?? []).Select(e => new EtatGed(e.Code, e.Libelle))], lu.Mode, lu.Message);
    }

    /// <summary>Les natures de la liste « Nature doc GED » (VIDIGED_PARAMETRAGE, type NATURE_DOC ; lot 15). Sans serveur : aucune.</summary>
    [JSInvokable("EcranGedJud.Natures")]
    public static Task<VueEtatsGed> Natures() => NaturesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    public static async Task<VueEtatsGed> NaturesAsync(ClientServeur? serveur, string? greffe)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les natures des documents", (s, g) =>
            s.LireAsync<EtatGedLu[]>(RoutesEcransMain.Pour(ModificationDocumentGed.Natures, g)));
        return new VueEtatsGed([.. (lu.Valeur ?? []).Select(e => new EtatGed(e.Code, e.Libelle))], lu.Mode, lu.Message);
    }

    // ===================================================================== LA GED DU GREFFE (lot 15 du plan-78e3a1ea : SED-009, SED-010)

    /// <summary>« Afficher le document » : le fichier du document <paramref name="numero"/> de la GED du greffe (RoutesGed.Fichier), a l'ecran
    /// s'il est un PDF ou une image (la visionneuse des documents produits), ouvert par Windows sinon ; ou pourquoi il ne s'ouvre pas.</summary>
    [JSInvokable("EcranGedJud.Ouvrir")]
    public static Task<VueDocumentProduit> Ouvrir(string numero) => OuvrirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, numero, EcranGenere.OuvrirParWindows);

    public static async Task<VueDocumentProduit> OuvrirAsync(ClientServeur? serveur, string? greffe, string numero, Action<string> ouvrirParWindows)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "le document", (s, g) => s.LireAsync<FichierGedLu>(RoutesGed.Pour(RoutesGed.Fichier, g, numero)));
        if (lu.Valeur is not { } f) return new VueDocumentProduit(EcranDocumentsProduits.Erreur, lu.Message ?? "Le document ne s'ouvre pas.", null, 0);
        if (f.Contenu is not { } contenu) return new VueDocumentProduit(EcranDocumentsProduits.Erreur, f.Motif ?? "Le document ne s'ouvre pas.", null, 0);
        if (f.Type is "application/pdf" || f.Type?.StartsWith("image/", StringComparison.Ordinal) == true)
            return new VueDocumentProduit(EcranDocumentsProduits.Affiche, null, new DocumentFiche(f.Type, [contenu]), Math.Max(1, f.Pages));
        // Un document Word, un HTML... : ecrit dans le dossier temporaire de l'agent et ouvert par Windows, comme RigAffichageDoc.
        var chemin = Path.Combine(Path.GetTempPath(), "RigV3", "ged", $"{numero}{Path.GetExtension(f.Nom)}");
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        await File.WriteAllBytesAsync(chemin, contenu);
        ouvrirParWindows(chemin);
        return new VueDocumentProduit(EcranDocumentsProduits.Word, $"« {f.Nom} » est ouvert dans son logiciel.", null, 0);
    }

    /// <summary>« Lier à une décision » : les decisions de l'affaire du document et celles auxquelles il est lie (RoutesGed.Decisions).</summary>
    [JSInvokable("EcranGedJud.Decisions")]
    public static Task<VueDecisionsGed> Decisions(string numero) => DecisionsAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, numero);

    public static async Task<VueDecisionsGed> DecisionsAsync(ClientServeur? serveur, string? greffe, string numero)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les décisions de l'affaire", (s, g) =>
            s.LireAsync<DecisionsDuDocument>(RoutesGed.Pour(RoutesGed.Decisions, g, numero)));
        return new VueDecisionsGed(lu.Mode, lu.Message, lu.Valeur);
    }

    /// <summary>Lier le document <paramref name="numero"/> aux decisions <paramref name="decisions"/> (celles qui manquent sont deliees).</summary>
    [JSInvokable("EcranGedJud.Lier")]
    public static Task<ResultatGeste> Lier(string numero, int[] decisions) => LierAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, numero, decisions);

    public static Task<ResultatGeste> LierAsync(ClientServeur? serveur, string? greffe, string numero, int[] decisions)
        => GesteGedAsync(serveur, greffe, RoutesGed.Lier, new LiensDocumentGed(numero, decisions));

    /// <summary>« Envoyer par e-mail » : diffuser les documents <paramref name="documents"/> aux destinataires, avec cet objet, ce texte et ce modele.</summary>
    [JSInvokable("EcranGedJud.Diffuser")]
    public static Task<ResultatGeste> Diffuser(string[] documents, DestinataireGed[] destinataires, string objet, string texte, string modele, string copieConforme)
        => DiffuserAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, documents, destinataires, objet, texte, modele, copieConforme);

    public static Task<ResultatGeste> DiffuserAsync(ClientServeur? serveur, string? greffe, string[] documents, DestinataireGed[] destinataires, string objet,
                                                    string texte, string? modele, string? copieConforme = null)
        => GesteGedAsync(serveur, greffe, RoutesGed.Diffuser, new DiffusionGed(documents, destinataires, objet, texte, modele, copieConforme));

    /// <summary>Les destinataires que la diffusion propose pour ces documents (RoutesGed.Destinataires). Sans serveur ou refuses : aucun, avec le motif.</summary>
    [JSInvokable("EcranGedJud.Destinataires")]
    public static Task<VueDestinatairesGed> Destinataires(string[] documents) => DestinatairesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, documents);

    public static async Task<VueDestinatairesGed> DestinatairesAsync(ClientServeur? serveur, string? greffe, string[] documents)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les destinataires", (s, g)
            => s.LireAsync<DestinataireProposeGed[]>(RoutesGed.Pour(RoutesGed.Destinataires, g) + "?documents=" + Uri.EscapeDataString(string.Join(';', documents))));
        return new VueDestinatairesGed(lu.Valeur ?? [], lu.Mode, lu.Message);
    }

    /// <summary>Les modeles de courriel que la diffusion propose (RoutesGed.Modeles). Sans serveur : aucun.</summary>
    [JSInvokable("EcranGedJud.Modeles")]
    public static Task<VueModelesGed> Modeles() => ModelesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    public static async Task<VueModelesGed> ModelesAsync(ClientServeur? serveur, string? greffe)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les modèles de courriel", (s, g) => s.LireAsync<ModeleCourrielGed[]>(RoutesGed.Pour(RoutesGed.Modeles, g)));
        return new VueModelesGed(lu.Valeur ?? [], lu.Mode, lu.Message);
    }

    /// <summary>Les types de copie conforme que la diffusion propose (RoutesGed.CopiesConformes). Sans serveur : aucun.</summary>
    [JSInvokable("EcranGedJud.CopiesConformes")]
    public static Task<VueCopiesConformesGed> CopiesConformes() => CopiesConformesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    public static async Task<VueCopiesConformesGed> CopiesConformesAsync(ClientServeur? serveur, string? greffe)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les types de copie conforme", (s, g) => s.LireAsync<CopieConformeGed[]>(RoutesGed.Pour(RoutesGed.CopiesConformes, g)));
        return new VueCopiesConformesGed(lu.Valeur ?? [], lu.Mode, lu.Message);
    }

    /// <summary>« Insérer un document » : ranger le fichier <paramref name="nom"/> (son contenu en base64) dans la GED de l'affaire.</summary>
    [JSInvokable("EcranGedJud.Deposer")]
    public static Task<ResultatGeste> Deposer(string typeEntite, int idEntite, string nom, string contenuBase64, string libelle, string nature)
        => DeposerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, typeEntite, idEntite, nom, contenuBase64, libelle, nature);

    public static Task<ResultatGeste> DeposerAsync(ClientServeur? serveur, string? greffe, string typeEntite, int idEntite, string nom, string contenuBase64,
                                                   string libelle, string nature)
    {
        byte[] contenu;
        try { contenu = Convert.FromBase64String(contenuBase64 ?? ""); }
        catch (FormatException) { return Task.FromResult(new ResultatGeste(false, $"« {nom} » n'a pas été lu : rien n'est rangé.")); }
        return GesteGedAsync(serveur, greffe, RoutesGed.Deposer, new DepotDocumentGed(typeEntite, idEntite, nom, contenu, libelle, nature));
    }

    /// <summary>Un geste de la GED du greffe : « Démonstration » sans serveur, sinon le serveur l'ecrit (ou le refuse, rien d'ecrit).</summary>
    internal static async Task<ResultatGeste> GesteGedAsync<T>(ClientServeur? serveur, string? greffe, string route, T corps)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        try
        {
            return await serveur.EnvoyerAsync<T, ResultatGeste>(RoutesGed.Pour(route, greffe), corps);
        }
        catch (ErreurServeur e) when (e.CodeHttp == 422 && RefusDuServeur(e.Corps) is { } refus) { return refus; }
        catch (ErreurServeur e)
        {
            return new ResultatGeste(false, $"Rien n'est enregistré : {LectureEcransMain.MotifDuRefus(e) ?? $"le serveur de RIG a répondu {e.CodeHttp} pour le greffe {greffe}."}");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return new ResultatGeste(false, $"Rien n'est enregistré : le serveur de RIG ne répond pas ({serveur.Adresse}).");
        }
    }

    private static ResultatGeste? RefusDuServeur(string? corps)
    {
        if (string.IsNullOrWhiteSpace(corps)) return null;
        try { return System.Text.Json.JsonSerializer.Deserialize<ResultatGeste>(corps, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)); }
        catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>La teinte d'un etat de VIDIGED_INDEX (V, VR, A, R) ; un autre code reste gris.</summary>
    internal static string Statut(string codeEtat) => codeEtat.Trim().ToUpperInvariant() switch
    {
        "V" or "VR" => "ok",
        "A" => "attente",
        "R" => "alerte",
        _ => "",
    };

    private static string? Jour(DateTime? d) => d?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static DocumentGedVue Vue(DocumentGedLu d) => new(
        d.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), d.Libelle.Length > 0 ? d.Libelle : "(sans libellé)", "",
        d.Entite, d.TypeEntite, d.Nature, Jour(d.DateDecision), Jour(d.DatePrevue) ?? "", d.DecisionsLiees, d.Etat, d.CodeEtat,
        Statut(d.CodeEtat), d.Entite, Jour(d.Reception), d.Commentaire, d.MotifRejet, [],
        d.Document, d.DansVidiged, d.CodeTypeEntite, d.IdEntite, d.CodeNature);
}

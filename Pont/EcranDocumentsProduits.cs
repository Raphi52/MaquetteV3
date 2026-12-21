using System.IO;
using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using System.Text.Json;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// fix-ok: lot 14 (SED-008) : trois actions de courriel ajoutees, fins de ligne CRLF rendues apres une reecriture, puis le corps renomme
// EnvoiParCourriel sur cause mesuree (CommandesWebCheck, error CS0104 : EnvoiDocument existait deja dans RigV3.Contrats.EcransMain).

// ============================================================
// « DOCUMENTS PRODUITS » (PROC_DOCUMENTS_PRODUITS) : ecran NEUF de la V3, « a maquetter » (lot 12 du plan-78e3a1ea, 20/12/2026 ; mode d'emploi :
// docs/reconstruction/editions-suivi.md). SED-003 : suivre, reediter, supprimer ou restaurer un document deja produit -- la « File des éditions »
// de RIG v2 (PROC_POOLEDITION, retiree du menu le 03/12/2026, ses regles reprises au serveur) ; SED-013 : afficher le document (un PDF ou une
// image) et en faire pivoter les pages.
//
// Le SERVEUR decide de tout (Serveur/Socle/Editions/Suivi, routes RoutesEditionsSuivi ; le document par RoutesEcransGeneres.DocumentEdition) :
// les regles de RIG v2, le droit POOL_EDIT, le moteur commun des documents, le journal des gestes. Ce pont ne recopie aucune regle : il rend la
// liste, ou le resultat d'un geste tel que le serveur l'a dit. Sans serveur : rien a montrer, rien ne s'ecrit (« demo »).
// SED-008 (lot 14, 21/12/2026 ; docs/reconstruction/editions-envoi.md) : envoyer le document par courriel, relancer un envoi en echec, annuler un
// envoi -- les trois gestes de la File des editions de RIG v2 sur les courriels, decides par le serveur (Serveur/Socle/EnvoiDocuments).
// ============================================================

/// <summary>Ce que l'agent cherche, tel que l'ecran le saisit (dates aaaa-mm-jj).</summary>
public sealed record CriteresDocumentsVue(string? Numero, string? Libelle, string? Destinataire, string? Du, string? Au, bool MesEditions,
                                          bool AvecSupprimees);

/// <summary>La liste. <paramref name="Mode"/> : « serveur » (la base du greffe), « demo » (sans serveur), « refuse », « erreur », « sans-greffe » ;
/// <paramref name="Message"/> : hors « serveur », pourquoi il n'y a pas de liste.</summary>
public sealed record VueDocumentsProduits(string Mode, string? Message, DocumentProduit[] Documents, int Total);

/// <summary>Un geste de l'ecran : <paramref name="Action"/> « reediter » (<paramref name="ModeReprise"/>, <paramref name="Remplacer"/>),
/// « supprimer », « restaurer » ou « pivoter » (<paramref name="Page"/>, <paramref name="Angle"/>) sur l'edition <paramref name="Id"/> ; et, SED-008
/// (lot 14), « courriel-envoyer », « courriel-relancer » (<paramref name="Adresse"/> : l'adresse saisie, null pour garder celle de l'edition) ou
/// « courriel-annuler ».</summary>
public sealed record GesteDocumentVue(string Action, int Id, string? ModeReprise = null, bool Remplacer = false, int Page = 1, int Angle = 90,
                                      string? Adresse = null);

/// <summary>Le document ouvert : « document » (il s'affiche, <paramref name="Document"/> et ses <paramref name="Pages"/>), « word » (ouvert par
/// Windows), « erreur » (le motif).</summary>
public sealed record VueDocumentProduit(string Mode, string? Message, DocumentFiche? Document, int Pages);

public static class EcranDocumentsProduits
{
    /// <summary>Le code de l'ecran (sans fiche V2 : un ecran neuf, qui reprend la « File des éditions » PROC_POOLEDITION).</summary>
    public const string Code = "PROC_DOCUMENTS_PRODUITS";

    /// <summary>Le nom de l'ecran (menu, catalogue des ecrans).</summary>
    public const string NomEcran = "Documents produits";

    public const string Serveur = "serveur", Affiche = "document", Word = "word", Erreur = "erreur";

    /// <summary>Les actions de <see cref="GesteDocumentVue"/>.</summary>
    public const string Reediter = "reediter", Supprimer = "supprimer", Restaurer = "restaurer", Pivoter = "pivoter";

    /// <summary>Les actions de l'envoi par courriel (SED-008, lot 14 : routes RoutesEnvoiDocuments, Serveur/Socle/EnvoiDocuments).</summary>
    public const string EnvoyerCourriel = "courriel-envoyer", RelancerCourriel = "courriel-relancer", AnnulerCourriel = "courriel-annuler";

    [JSInvokable("EcranDocumentsProduits.Lire")]
    public static Task<VueDocumentsProduits> Lire(CriteresDocumentsVue? criteres) => LireAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, criteres);

    [JSInvokable("EcranDocumentsProduits.Agir")]
    public static Task<ResultatGeste> Agir(GesteDocumentVue geste) => AgirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, geste);

    [JSInvokable("EcranDocumentsProduits.Document")]
    public static Task<VueDocumentProduit> Document(int idEdition) => DocumentAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, idEdition);

    /// <summary>Les documents produits que <paramref name="criteres"/> cherche (null : tous, les plus recents d'abord).</summary>
    public static async Task<VueDocumentsProduits> LireAsync(ClientServeur? serveur, string? greffe, CriteresDocumentsVue? criteres)
    {
        var c = criteres ?? new CriteresDocumentsVue(null, null, null, null, null, false, false);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les documents produits", (s, g) => s.LireAsync<DocumentsProduits>(Adresse(g, c)));
        return lu.Mode == Serveur && lu.Valeur is { } d
            ? new VueDocumentsProduits(Serveur, null, d.Documents, d.Total)
            : new VueDocumentsProduits(lu.Mode, lu.Message ?? "Sans serveur RIG : les documents produits vivent dans la base du greffe, rien à montrer ici.", [], 0);
    }

    /// <summary>L'adresse de la liste et ses criteres.</summary>
    internal static string Adresse(string greffe, CriteresDocumentsVue c)
    {
        var parametres = new List<string>();
        void Ajouter(string nom, string? valeur) { if (!string.IsNullOrWhiteSpace(valeur)) parametres.Add($"{nom}={Uri.EscapeDataString(valeur.Trim())}"); }
        Ajouter("numero", c.Numero);
        Ajouter("libelle", c.Libelle);
        Ajouter("destinataire", c.Destinataire);
        Ajouter("du", c.Du);
        Ajouter("au", c.Au);
        if (c.MesEditions) parametres.Add("mes=true");
        if (c.AvecSupprimees) parametres.Add("supprimees=true");
        var route = RoutesEditionsSuivi.Pour(RoutesEditionsSuivi.Liste, greffe);
        return parametres.Count == 0 ? route : route + "?" + string.Join("&", parametres);
    }

    /// <summary>Un geste : le resultat, le refus de RIG v2 (422, tel quel) ou de droit (403, son motif), ou la panne -- jamais un faux succes.</summary>
    public static async Task<ResultatGeste> AgirAsync(ClientServeur? serveur, string? greffe, GesteDocumentVue geste)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        try
        {
            return geste.Action switch
            {
                Reediter => await serveur.EnvoyerAsync<ReeditionDocument, ResultatGeste>(RoutesEditionsSuivi.Pour(RoutesEditionsSuivi.Reediter, greffe),
                                                                                         new ReeditionDocument(geste.Id, geste.ModeReprise, geste.Remplacer)),
                Supprimer => await serveur.EnvoyerAsync<DocumentSuivi, ResultatGeste>(RoutesEditionsSuivi.Pour(RoutesEditionsSuivi.Supprimer, greffe),
                                                                                       new DocumentSuivi(geste.Id)),
                Restaurer => await serveur.EnvoyerAsync<DocumentSuivi, ResultatGeste>(RoutesEditionsSuivi.Pour(RoutesEditionsSuivi.Restaurer, greffe),
                                                                                       new DocumentSuivi(geste.Id)),
                Pivoter => await serveur.EnvoyerAsync<RotationPage, ResultatGeste>(RoutesEditionsSuivi.Pour(RoutesEditionsSuivi.Pivoter, greffe),
                                                                                    new RotationPage(geste.Id, geste.Page, geste.Angle)),
                EnvoyerCourriel => await serveur.EnvoyerAsync<EnvoiParCourriel, ResultatGeste>(RoutesEnvoiDocuments.Pour(RoutesEnvoiDocuments.Envoyer, greffe),
                                                                                             new EnvoiParCourriel(geste.Id, geste.Adresse)),
                RelancerCourriel => await serveur.EnvoyerAsync<EnvoiParCourriel, ResultatGeste>(RoutesEnvoiDocuments.Pour(RoutesEnvoiDocuments.Relancer, greffe),
                                                                                              new EnvoiParCourriel(geste.Id, geste.Adresse)),
                AnnulerCourriel => await serveur.EnvoyerAsync<EnvoiParCourriel, ResultatGeste>(RoutesEnvoiDocuments.Pour(RoutesEnvoiDocuments.Annuler, greffe),
                                                                                             new EnvoiParCourriel(geste.Id)),
                _ => new ResultatGeste(false, $"« {geste.Action} » n'est pas un geste de l'écran : rien n'est enregistré."),
            };
        }
        catch (ErreurServeur e) when (e.CodeHttp == 422 && Refus(e.Corps) is { } refus) { return refus; }
        catch (ErreurServeur e) { return new ResultatGeste(false, $"Rien n'est enregistré : {LectureEcransMain.MotifDuRefus(e) ?? $"le serveur de RIG a répondu {e.CodeHttp} pour le greffe {greffe}."}"); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return new ResultatGeste(false, $"Rien n'est enregistré : le serveur de RIG ne répond pas ({serveur.Adresse}).");
        }
    }

    /// <summary>Le document produit de l'edition <paramref name="idEdition"/>, lu comme l'ouvre le tableau des editions (EcranGenere.OuvrirEditionAsync :
    /// un PDF ou une image a l'ecran, un autre format ouvert par Windows), avec le nombre de pages d'un PDF (la visionneuse les fait pivoter une a une).</summary>
    public static async Task<VueDocumentProduit> DocumentAsync(ClientServeur? serveur, string? greffe, int idEdition)
    {
        var vue = await EcranGenere.OuvrirEditionAsync(serveur, greffe, idEdition, EcranGenere.OuvrirParWindows);
        if (vue.Mode != "pdf" || vue.Document is not { Pages: [var contenu, ..] } document) return new VueDocumentProduit(vue.Mode == "word" ? Word : Erreur, vue.Message, null, 0);
        return new VueDocumentProduit(Affiche, null, document, document.Type == "application/pdf" ? PagesDuPdf(contenu) : 1);
    }

    /// <summary>Le nombre de pages d'un PDF (PDFsharp, sans l'ouvrir en ecriture) ; 1 s'il ne se lit pas (la visionneuse PDF pagine seule).</summary>
    internal static int PagesDuPdf(byte[] pdf)
    {
        try
        {
            using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.InformationOnly);
            return Math.Max(1, document.PageCount);
        }
        catch (Exception e) when (e is PdfReaderException or InvalidOperationException or NotImplementedException) { return 1; }
    }

    private static ResultatGeste? Refus(string? corps)
    {
        if (string.IsNullOrWhiteSpace(corps)) return null;
        try { return JsonSerializer.Deserialize<ResultatGeste>(corps, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { return null; }
    }
}

using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransMain;

public static partial class EcritureCommandesWeb
{
    private const string Perimee = "La pièce, les choix ou le destinataire ont changé. Rouvrez l’aperçu.";
    private const string Inconnue = "Cette pièce ne correspond pas à la commande.";
    private const string Indisponible = "La maquette ou ses données de fusion ne sont pas disponibles pour cet aperçu.";
    private static readonly JsonSerializerOptions JsonPieces = new(JsonSerializerDefaults.Web)
        { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };

    // NéoRIG 75b5223b3, DocumentsValidation.cs:65-73, RegleRetouche.cs:13-28.
    // La liste est produite par PreparerPiecesAsync, jamais par le poste. Une lettre ne suffit pas.
    private static bool Delivrable(IEnumerable<DocumentValidation> pieces) => pieces.Any(p => !p.Lettre);
    private static bool Identifiee(Preparation p, ChoixPieceCommande? c) =>
        c is not null && c.Commande == p.Id && !string.IsNullOrWhiteSpace(c.Maquette) &&
        p.Documents?.Count(d => d.Maquette == c.Maquette) == 1;
    private static bool Modifiable(DocumentValidation piece) =>
        piece.Maquette.ToUpperInvariant() is not ("FACT_3_IMP" or "ETASYNT_1_IMP" or "KBISEDIT_1_PDF")
        && (piece.Lettre || piece.Maquette == MaquetteEtatEndettement || piece.Certificat is not null);

    internal static async Task<ApercuPieceCommande?> ApercuAsync(SqlConnection cn, Appelant agent, string greffe,
        DemandeApercuCommande demande, CancellationToken ct)
    {
        if (demande?.Piece is not { Retirer:false } c || demande.Valeurs is null) return new(Inconnue);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Decider,
            [c.Commande.ToString(CultureInfo.InvariantCulture)], demande.Valeurs), agent, DateTime.Now, new());
        if (!await AdressesCommandesWeb.AutoriseAsync(cn, agent, greffe, ct, geste)) return null;
        var (p, motif) = await PreparerPiecesAsync(geste, greffe, false, true, ct);
        if (p is null) return new(motif);
        if (!Identifiee(p,c)) return new(Inconnue);
        var (livraison, erreur) = await AdressesCommandesWeb.LivraisonEffectiveAsync(geste, greffe, p.Id, FluxCommandeWeb.Lire(p.Flux), ct);
        if (erreur is not null || livraison is null) return new(erreur ?? Indisponible);
        return (await RendreAsync(geste, greffe, p, livraison, c, ct)).Vue;
    }

    // Le pli conserve le fichier créé par le serveur. Il ne peut être repris pour une autre adresse.
    internal sealed record CorrectionPiece(byte[] Document, string Destination);
    private static string Empreinte(object valeur) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(valeur)));
    private static string Destination(FluxCommandeWeb flux, string gestion, string siren, string designation)
    {
        var d = Destinataire(flux);
        return Empreinte(new { d.Nom, d.Bloc, d.CodePostal, d.Localite, gestion, siren, designation });
    }

    private static async Task<string?> AppliquerPiecesAsync(GesteEnCours geste, string greffe, Preparation p, CancellationToken ct)
    {
        ChoixPieceCommande[]? choix;
        try { choix = JsonSerializer.Deserialize<ChoixPieceCommande[]>(geste.Demande.Valeurs[RoutesEnvoisCommandesWeb.ChampPieces], JsonPieces); }
        catch (JsonException) { return Inconnue; }
        if (choix is not { Length: > 0 } || p.Documents is null || choix.Any(c => !Identifiee(p,c)) ||
            choix.DistinctBy(c => c.Maquette).Count() != choix.Length) return Inconnue;
        var (flux, erreur) = await AdressesCommandesWeb.LivraisonEffectiveAsync(geste, greffe, p.Id, FluxCommandeWeb.Lire(p.Flux), ct);
        if (erreur is not null || flux is null) return erreur ?? Indisponible;
        var corrections = new Dictionary<string, CorrectionPiece>();
        foreach (var c in choix)
        {
            var piece = p.Documents.Single(d => d.Maquette == c.Maquette);
            if (!Modifiable(piece)) return Inconnue;
            if (c.Retirer)
            {
                // DocumentsValidation.cs:145-146, UneLettreParEnveloppe. Une substitution reste indissociable.
                if (piece.Lettre || piece.Certificat?.Fusion is not null || c.Textes is not null || c.Version is not null)
                    return "Cette pièce obligatoire ne peut pas être retirée.";
                continue;
            }
            if (c.Textes is null || string.IsNullOrEmpty(c.Version)) return Perimee;
            var (vue, document) = await RendreAsync(geste, greffe, p, flux, c, ct);
            if (document is null) return vue.Refus ?? Perimee;
            corrections.Add(c.Maquette, new(document, Destination(flux, p.Gestion, p.Siren, p.Designation)));
        }
        foreach (var c in choix)
        {
            int i = p.Documents.FindIndex(d => d.Maquette == c.Maquette);
            if (c.Retirer) { p.Documents.RemoveAt(i); p.Mails.Remove(c.Maquette); }
            else p.Documents[i] = p.Documents[i] with { Correction = corrections[c.Maquette] };
        }
        return Delivrable(p.Documents) ? null : RienADelivrer;
    }

    // NéoRIG 75b5223b3, EditionValidationDemandeEditionV2.cs:437-450. Le courriel désigne
    // exactement cette même ligne via DMEEE_ID_DMNED (EnvoisCommandesWeb.DemanderAsync).
    private static async Task<string?> RattacherCorrectionAsync(GesteEnCours geste, Validee v, DocumentValidation d, CancellationToken ct)
    {
        var correction = d.Correction!;
        if (v.Flux is null || correction.Destination != Destination(v.Flux, v.Gestion, v.Siren, v.Designation)) return Perimee;
        var numero = await EcrivainListeDeliberes.RangerAsync(geste, correction.Document, "maquette.doc", ct);
        int n = await geste.EcrireAsync("""
            UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT='P', DMNED_NUM_DOCUMENT_EDITION=@numero
            WHERE DMNED_ID_DMND=@demande AND DMNED_CODE_MAQUETTE=@modele AND DMNED_NUM_DOCUMENT_EDITION IS NULL
            """, ct, new("@numero", numero), new("@demande", v.Demande), new("@modele", d.Maquette));
        return n == 1 ? null : Inconnue;
    }

    // NéoRIG 75b5223b3, MaquettesV3.cs:19-43, RessourcesEditionGreffe.cs:386-423.
    // Les maquettes HTML V3 priment sur la maquette RIG classique du même greffe.
    private static async Task<MoteurModelesHtml.Modele?> ModelePieceAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.MAQUETTE", ct)).Contains("MQTT_NUM_DOCUMENT")) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) m.MQTT_CODE_MAQUETTE,g.GDRG_NOM_FICHIER,g.GDRG_FICHIER
            FROM v2.MAQUETTE m WITH (HOLDLOCK) JOIN v2.GED_RIG g WITH (HOLDLOCK) ON g.GDRG_NUM_DOCUMENT=m.MQTT_NUM_DOCUMENT
            WHERE m.MQTT_CODE_MAQUETTE IN (@html,@code)
            ORDER BY CASE WHEN m.MQTT_CODE_MAQUETTE=@html THEN 0 ELSE 1 END
            """,ct,new("@html",code+"_HTML_V3"),new("@code",code));
        if (!await r.ReadAsync(ct) || r[2] is not byte[] archive) return null;
        string nom = r[1].ToString()!.Trim();
        if (r.GetString(0).Trim() == code) return MoteurModelesHtml.Lire(code,nom,archive);
        var fichier = FichierGed.Extraire(archive,nom,out _);
        if (fichier is null) return null;
        var html = new UTF8Encoding(false,true).GetString(fichier).TrimStart('\uFEFF');
        return new(code,"maquette.html",html,null,"",[]);
    }

    private static async Task<(ApercuPieceCommande Vue, byte[]? Document)> RendreAsync(GesteEnCours geste,
        string greffe, Preparation p, FluxCommandeWeb flux, ChoixPieceCommande c, CancellationToken ct)
    {
        var piece = p.Documents!.Single(d => d.Maquette == c.Maquette);
        try
        {
            var modele = await ModelePieceAsync(geste, c.Maquette, ct);
            if (modele is null || MoteurModelesHtml.NonRepris(modele) is not null || MoteurModelesHtml.References(modele).Count != 0)
                return (new(Indisponible),null);
            var d = Destinataire(flux);
            var version = Empreinte(new { geste.Base.Database, greffe, Agent = geste.Agent.Id, p.Id, p.Reference,
                p.IdCible, p.NonInscrit, p.Siren, p.Designation, p.Gestion, p.Documents, p.Decision?.Vue.Version,
                p.Flux, d.Nom, d.Bloc, c.Maquette, modele, Jour = geste.Maintenant.Date,
                Mail = p.Mails.GetValueOrDefault(c.Maquette) });
            if (c.Version != version && (c.Version is not null || c.Textes is not null)) return (new(Perimee),null);
            return FusionnerPiece(modele, d.Nom, d.Bloc, geste.Maintenant, version, c.Textes, Modifiable(piece));
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or DecoderFallbackException)
        {
            return (new(Indisponible),null);
        }
    }

    // NéoRIG 75b5223b3, FusionHtmlV3.cs:24-44 et MoteurAspose.cs:54-70. Les champs
    // globaux restent sous contrôle serveur. Ne jamais produire une pièce aux champs non résolus.
    private static (ApercuPieceCommande,byte[]?) FusionnerPiece(MoteurModelesHtml.Modele modele, string nom,
        string bloc, DateTime date, string version, string[]? modifications, bool modifiable)
    {
        var html = modele.Corps.Replace("{{AdresseDestinataire}}", "(AdresseDestinataire)", StringComparison.Ordinal)
            .Replace("{{DesignationDestinataire}}", "(DesignationDestinataire)", StringComparison.Ordinal);
        if (html.Contains("{{") || html.Contains("{~") || modele.Entete is not null)
            return (new(Indisponible),null);
        html = Regex.Replace(html, @"<!doctype html>", "", RegexOptions.IgnoreCase)
            .Replace("&nbsp;", "&#160;", StringComparison.Ordinal);
        html = Regex.Replace(html, @"<(br|hr|img|meta|col)(\s[^<>]*?)?(?<!/)>", "<$1$2/>", RegexOptions.IgnoreCase);
        var page = XElement.Parse(html,LoadOptions.PreserveWhitespace);
        var corps = page.DescendantsAndSelf().SingleOrDefault(e => e.Name.LocalName == "body");
        if (corps is null) return (new(Indisponible),null);
        var textes = corps.DescendantNodes().OfType<XText>().Where(t => t is not XCData &&
            t.Parent!.Name.LocalName is "p" or "span" or "b" or "strong" or "i" or "td" or "div" &&
            !string.IsNullOrWhiteSpace(t.Value) && !Regex.IsMatch(t.Value,@"\(\w+\)")).ToArray();
        if (modifications is not null && (!modifiable || textes.Length == 0 || modifications.Length != textes.Length ||
            modifications.Any(t => string.IsNullOrWhiteSpace(t) || t.Any(ch => char.IsControl(ch) && ch is not ('\n' or '\r' or '\t')))))
            return (new("Correction de texte invalide."),null);
        // Aucun texte saisi ne repasse dans la fusion. Des marqueurs propres à cette opération
        // préservent les nœuds de texte même si une correction contient une balise ou un champ RIG.
        var contenu = modifications ?? textes.Select(t => t.Value).ToArray();
        string prefixe = Guid.NewGuid().ToString("N");
        for (int i=0;i<textes.Length;i++) textes[i].Value = prefixe+i+"!";
        var parametres = new Dictionary<string,string>
        {
            ["ADRESSE_POSTALE_DESTINATAIRE"] = WebUtility.HtmlEncode(bloc),
            ["DESIGNATION_DESTINATAIRE"] = WebUtility.HtmlEncode(nom)
        };
        var contexte = new MoteurModelesHtml.Contexte(new Dictionary<string,string>(),parametres,
            new Dictionary<string,MoteurModelesHtml.ElementFusion>(),null,false,date);
        var fusion = MoteurModelesHtml.Fabriquer(modele with { Corps=page.ToString(SaveOptions.DisableFormatting) },
            new XmlDocument(), contexte);
        string resultat = fusion.Corps;
        for (int i=0;i<contenu.Length;i++)
            resultat = resultat.Replace(prefixe+i+"!", WebUtility.HtmlEncode(contenu[i]).ReplaceLineEndings("<br/>"), StringComparison.Ordinal);
        var document = MoteurModelesHtml.Mhtml(modele,resultat,null,[]);
        return (new(null,version,resultat,modifiable && textes.Length>0 ? contenu : null),document);
    }
}

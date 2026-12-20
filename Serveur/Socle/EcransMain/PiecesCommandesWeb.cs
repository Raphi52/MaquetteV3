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
        DemandeApercuCommande demande, CancellationToken ct, string? commun = null)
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
        return (await RendreAsync(geste, greffe, p, livraison, c, commun, ct)).Vue;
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

    private static async Task<string?> AppliquerPiecesAsync(GesteEnCours geste, string greffe, Preparation p, string? commun, CancellationToken ct)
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
            var (vue, document) = await RendreAsync(geste, greffe, p, flux, c, commun, ct);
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

    // NéoRIG 75b5223b3, RessourcesEditionGreffe.cs:350-413, SourcesEditionLot1.cs:287-310,457-510.
    // Les lettres et certificats lot 1 viennent des répertoires du greffe et de COMMON.
    // Pour le lot 2, ne jamais retomber sur l'ancien modèle si la V3 référencée est illisible.
    private static async Task<MoteurModelesHtml.Modele?> ModelePieceAsync(GesteEnCours geste,
        DocumentValidation piece, string? commun, CancellationToken ct)
    {
        static MoteurModelesHtml.Modele Html(string code, byte[] fichier) =>
            new(code, "maquette.html", new UTF8Encoding(false, true).GetString(fichier).TrimStart('\uFEFF'), null, "", []);

        string code = piece.Maquette;
        if (piece.Maquette != MaquetteEtatEndettement && piece.Certificat?.Fusion?.Generation is null or "RIG_LOT_UN")
        {
            if (string.IsNullOrWhiteSpace(commun) || !Regex.IsMatch(code, @"\A[A-Za-z0-9_-]+\z")) return null;
            var site = await GreffeEditions.CodeGreffeAsync(geste.Base, ct, geste.Transaction);
            if (site.Length == 0) return null;
            await using var cn = new SqlConnection(new SqlConnectionStringBuilder(commun)
                { ApplicationIntent = ApplicationIntent.ReadOnly }.ConnectionString);
            await cn.OpenAsync(ct);
            await using var cmd = new SqlCommand("""
                SELECT GRF_PATH_MAQUETTE_LOT1 FROM dbo.GREFFE
                WHERE GRF_CODE_GREFFE IN (@greffe,'COMMON')
                ORDER BY CASE WHEN GRF_CODE_GREFFE=@greffe THEN 0 ELSE 1 END
                """, cn);
            cmd.Parameters.AddWithValue("@greffe", site);
            await using var chemins = await cmd.ExecuteReaderAsync(ct);
            while (await chemins.ReadAsync(ct))
            {
                string racine = chemins[0].ToString()!.Trim();
                if (!Path.IsPathFullyQualified(racine)) continue;
                try { return Html(code, await File.ReadAllBytesAsync(Path.Combine(racine, code + ".v3.html"), ct)); }
                catch (FileNotFoundException) { continue; } // absence locale : essayer le modèle commun
            }
            return null;
        }
        var generation = piece.Certificat?.Fusion?.Generation;
        if (piece.Maquette == MaquetteEtatEndettement)
        {
            var parametre = await ParametreEtatAsync(geste, ct);
            if (parametre is null || parametre.Maquette != code) return null;
            generation = parametre.TypeGeneration;
        }
        if (generation != MoteurModelesHtml.TypeGeneration ||
            !(await EditionsV2.ColonnesAsync(geste, "v2.MAQUETTE", ct)).Contains("MQTT_NUM_DOCUMENT")) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) m.MQTT_CODE_MAQUETTE,g.GDRG_NOM_FICHIER,g.GDRG_FICHIER
            FROM v2.MAQUETTE m WITH (HOLDLOCK) LEFT JOIN v2.GED_RIG g WITH (HOLDLOCK) ON g.GDRG_NUM_DOCUMENT=m.MQTT_NUM_DOCUMENT
            WHERE m.MQTT_CODE_MAQUETTE IN (@html,@docx,@code) AND NULLIF(TRIM(m.MQTT_NUM_DOCUMENT),'') IS NOT NULL
            ORDER BY CASE m.MQTT_CODE_MAQUETTE WHEN @html THEN 0 WHEN @docx THEN 1 ELSE 2 END
            """, ct, new("@html", code+"_HTML_V3"), new("@docx", code+"_DOCX_V3"), new("@code", code));
        if (!await r.ReadAsync(ct) || r[2] is not byte[] archive) return null;
        string nom = r[1].ToString()!.Trim();
        string cle = r.GetString(0).Trim();
        if (cle.Equals(code, StringComparison.OrdinalIgnoreCase)) return MoteurModelesHtml.Lire(code, nom, archive);
        if (!cle.Equals(code+"_HTML_V3", StringComparison.OrdinalIgnoreCase)) return null;
        return FichierGed.Extraire(archive, nom, out _) is { } fichier ? Html(code, fichier) : null;
    }

    // NéoRIG 75b5223b3, CompositionEntrepriseEnteteEdition.cs:39-40, CompositionEnteteEtatEndettement.cs:42,
    // CompositionTypeInscription.cs:15-26, ParametreInscriptionEndettementEditionEntityType.cs:33-89,
    // LegacyInscriptionParameterName.cs:28-31 et SelectionParametresInscription.cs:15-20.
    private sealed record BlocPiece(string Etape, string Operation, Dictionary<string,string> Champs);

    private static async Task<List<BlocPiece>> DonneesPieceAsync(GesteEnCours geste, Preparation p,
        DocumentValidation piece, CancellationToken ct)
    {
        List<BlocPiece> blocs = [];
        if (piece.Maquette != MaquetteEtatEndettement)
        {
            // OperationsCommunesLot1.cs:20,56-61. Ne pas deviner de numéro de demande avant validation.
            if (piece.Certificat?.Fusion is null)
                blocs.Add(new("nos références", "nos références", new() { ["N° de gestion"] = p.Gestion }));
            return blocs;
        }
        blocs.Add(new("Entete etat endettement", "Entreprise", new()
        {
            ["ENTRP_DESIGNATION"] = p.Designation, ["ENTRP_SIREN"] = p.Siren
        }));
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.INSCRIPTION_PARAMETRE", ct)).Contains("INEDTP_PARAM_NOM"))
            return blocs;
        await using var r = await geste.LireAsync("""
            SELECT NULLIF(TRIM(INEDTP_TYPE_INSCRIPTION),''), TRIM(INEDTP_PARAM_NOM), INEDTP_PARAM_VALEUR
            FROM v2.INSCRIPTION_PARAMETRE WITH (HOLDLOCK)
            WHERE INEDTP_PARAM_DATE_ACTIVATION<=@jour AND INEDTP_PARAM_NOM IN
                ('EditionTexteLegaux','25','EditionTitre','23','EditionTexteParticulier','24')
            ORDER BY INEDTP_PARAM_DATE_ACTIVATION DESC
            """, ct, new SqlParameter("@jour", geste.Maintenant));
        var parametres = new Dictionary<(string Type,string Champ),string>();
        while (await r.ReadAsync(ct))
        {
            string champ = r.GetString(1) switch
            {
                "EditionTexteLegaux" or "25" => "TexteLegaux",
                "EditionTitre" or "23" => "Titre",
                "EditionTexteParticulier" or "24" => "TexteParticulier",
                _ => throw new InvalidDataException()
            };
            parametres.TryAdd((r[0].ToString()!, champ), r[2].ToString()!);
        }
        foreach (var type in piece.Types)
        {
            string Texte(string champ) => parametres.GetValueOrDefault((type, champ)) ??
                parametres.GetValueOrDefault(("", champ)) ?? "";
            blocs.Add(new("CompositionInscription", "BlocTitreNeant", new()
            {
                ["TexteLegaux"] = Texte("TexteLegaux"), ["Titre"] = Texte("Titre"),
                ["TexteParticulier"] = Texte("TexteParticulier")
            }));
        }
        return blocs;
    }

    private static async Task<(ApercuPieceCommande Vue, byte[]? Document)> RendreAsync(GesteEnCours geste,
        string greffe, Preparation p, FluxCommandeWeb flux, ChoixPieceCommande c, string? commun, CancellationToken ct)
    {
        var piece = p.Documents!.Single(d => d.Maquette == c.Maquette);
        try
        {
            var modele = await ModelePieceAsync(geste, piece, commun, ct);
            if (modele is null || MoteurModelesHtml.NonRepris(modele) is not null || modele.Entete is not null)
                return (new(Indisponible),null);
            var d = Destinataire(flux);
            var parametres = new Dictionary<string,string>
            {
                ["ADRESSE_POSTALE_DESTINATAIRE"] = WebUtility.HtmlEncode(d.Bloc),
                ["DESIGNATION_DESTINATAIRE"] = WebUtility.HtmlEncode(d.Nom)
            };
            var donnees = await DonneesPieceAsync(geste, p, piece, ct);
            var noms = await MoteurModelesHtml.GreffeAsync(geste.Base, ct, geste.Transaction);
            IReadOnlyDictionary<string,MoteurModelesHtml.ElementFusion> images =
                Regex.IsMatch(modele.Corps, @"%%|\{\{image\.|\(Sceau\)", RegexOptions.IgnoreCase)
                ? await MoteurModelesHtml.ElementsAsync(geste.Base, ct, geste.Transaction)
                : new Dictionary<string,MoteurModelesHtml.ElementFusion>();
            var contexte = new MoteurModelesHtml.Contexte(noms, parametres, images, null, false, geste.Maintenant);
            var version = Empreinte(new { geste.Base.Database, greffe, Agent = geste.Agent.Id, p.Id, p.Reference,
                p.IdCible, p.NonInscrit, p.Siren, p.Designation, p.Gestion, p.Documents, p.Decision?.Vue.Version,
                p.Flux, d.Nom, d.Bloc, c.Maquette, modele, donnees, noms, images, Jour = geste.Maintenant.Date,
                Mail = p.Mails.GetValueOrDefault(c.Maquette) });
            if (c.Version != version && (c.Version is not null || c.Textes is not null)) return (new(Perimee),null);
            return FusionnerPiece(modele, contexte, donnees, version, c.Textes, Modifiable(piece));
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or DecoderFallbackException
            or IOException or UnauthorizedAccessException or SqlException or RegexMatchTimeoutException)
        {
            return (new(Indisponible),null);
        }
    }

    // Même flux pour les ULT de la maquette classique et les régions HTML v3.
    // NéoRIG 75b5223b3, FusionHtmlV3.cs:81-115,326-375. Une référence non résolue
    // interdit la retouche : elle ne doit pas figer une pièce incomplète dans la GED.
    private static XmlDocument FluxPiece(MoteurModelesHtml.Modele modele, List<BlocPiece> blocs)
    {
        foreach (var (etape, operation, ult) in MoteurModelesHtml.References(modele))
            if (!blocs.Any(b => b.Etape == etape && b.Operation == operation && b.Champs.ContainsKey(ult)))
                throw new InvalidDataException();
        var racine = new XElement("FLUX", blocs.Select(b =>
            new XElement("ETAPE", new XAttribute("LIBELLE", b.Etape),
                new XElement("OPERATION", new XAttribute("LIBELLE", b.Operation), b.Champs.Select(kv =>
                    new XElement("ULT", new XAttribute("LIBELLE", kv.Key), new XAttribute("VALEUR", kv.Value)))))));
        using var lecteur = racine.CreateReader();
        var xml = new XmlDocument { XmlResolver = null };
        xml.Load(lecteur);
        return xml;
    }

    private static string ChampsPiece(string html, List<BlocPiece> blocs, MoteurModelesHtml.Contexte contexte)
    {
        var delai = TimeSpan.FromSeconds(10);
        // IndexChamps.cs:9-11,19-43 : les globales d'abord, puis les noms qualifiés ou courts.
        static string Cle(string nom) => nom.Replace(" ", "").Replace("_", "").ToUpperInvariant();
        var champs = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (cle, valeur) in contexte.Greffe)
            champs[Cle(cle)] = WebUtility.HtmlEncode(valeur).Replace("&lt;BR&gt;", "<br/>", StringComparison.Ordinal);
        champs["AdresseDestinataire"] = "(AdresseDestinataire)";
        champs["DesignationDestinataire"] = "(DesignationDestinataire)";
        champs["Date"] = "(Date)";
        champs["Heure"] = "(Heure)";
        foreach (var b in blocs)
            foreach (var (cle, brut) in b.Champs)
            {
                string valeur = MoteurModelesHtml.FiltrerValeur(WebUtility.HtmlEncode(brut));
                champs.TryAdd(Cle($"{b.Etape}-{b.Operation}-{cle}"), valeur);
                champs.TryAdd(Cle(cle), valeur);
            }
        string Champ(string nom, BlocPiece? bloc)
        {
            if (nom.StartsWith("image.", StringComparison.OrdinalIgnoreCase)) return "%%" + nom[6..] + "%%";
            if (nom.StartsWith("greffe.", StringComparison.OrdinalIgnoreCase)) nom = nom[7..];
            string cle = Cle(nom);
            if (bloc is not null)
                foreach (var (champ, brut) in bloc.Champs)
                    if (Cle(champ) == cle || Cle($"{bloc.Etape}-{bloc.Operation}-{champ}") == cle)
                        return MoteurModelesHtml.FiltrerValeur(WebUtility.HtmlEncode(brut));
            if (!champs.TryGetValue(cle, out string? valeur) || (valeur.Length == 0 &&
                contexte.Greffe.Keys.Any(k => Cle(k) == cle))) throw new InvalidDataException();
            return valeur;
        }
        string Remplir(string fragment, BlocPiece? bloc) =>
            Regex.Replace(fragment, @"\{\{([^{}#/]+)\}\}", m => Champ(m.Groups[1].Value.Trim(), bloc), RegexOptions.None, delai);
        html = Regex.Replace(html, @"\{\{#([^{}]+)\}\}(.*?)\{\{/\1\}\}", m =>
        {
            string region = m.Groups[1].Value.Trim();
            var lignes = blocs.Where(b => Cle(b.Operation) == Cle(region) || Cle(b.Etape) == Cle(region)).ToList();
            if (lignes.Count == 0) throw new InvalidDataException();
            return string.Concat(lignes.Select(b => Remplir(m.Groups[2].Value, b)));
        }, RegexOptions.Singleline, delai);
        html = Remplir(html, null);
        if (html.Contains("{{") || html.Contains("}}")) throw new InvalidDataException();
        return html;
    }

    private static (ApercuPieceCommande,byte[]?) FusionnerPiece(MoteurModelesHtml.Modele modele,
        MoteurModelesHtml.Contexte contexte, List<BlocPiece> blocs, string version, string[]? modifications, bool modifiable)
    {
        var html = Regex.Replace(modele.Corps, @"<!doctype html>", "", RegexOptions.IgnoreCase)
            .Replace("&nbsp;", "&#160;", StringComparison.Ordinal);
        html = Regex.Replace(html, @"<(br|hr|img|meta|col)(\s[^<>]*?)?(?<!/)>", "<$1$2/>", RegexOptions.IgnoreCase);
        var page = XElement.Parse(html,LoadOptions.PreserveWhitespace);
        var corps = page.DescendantsAndSelf().Where(e => e.Name.LocalName == "body").ToArray();
        if (corps.Length != 1) return (new(Indisponible),null);
        var textes = corps[0].DescendantNodes().OfType<XText>().Where(t => t is not XCData &&
            t.Parent!.Name.LocalName is "p" or "span" or "b" or "strong" or "i" or "td" or "div" &&
            !string.IsNullOrWhiteSpace(t.Value) && !Regex.IsMatch(t.Value,@"\([^()]*\)|[{}\[\]¤~]|%%")).ToArray();
        if (modifications is not null && (!modifiable || textes.Length == 0 || modifications.Length != textes.Length ||
            modifications.Any(t => string.IsNullOrWhiteSpace(t) || t.Any(ch => char.IsControl(ch) && ch is not ('\n' or '\r' or '\t')))))
            return (new("Correction de texte invalide."),null);
        var contenu = modifications ?? textes.Select(t => t.Value).ToArray();
        string prefixe = Guid.NewGuid().ToString("N");
        for (int i=0;i<textes.Length;i++) textes[i].Value = prefixe+i+"!";
        html = ChampsPiece(page.ToString(SaveOptions.DisableFormatting), blocs, contexte);
        // Une fonction CSS (rgb, calc, etc.) n'est pas un champ de fusion.
        foreach (Match m in Regex.Matches(html, @"(?<![\w-])\(([\w ]+)\)"))
        {
            string nom = m.Groups[1].Value;
            if (nom is "Date" or "Heure") continue;
            if (nom is "AdresseDestinataire" or "DesignationDestinataire")
            {
                if (string.IsNullOrWhiteSpace(contexte.Parametres[nom == "AdresseDestinataire"
                    ? "ADRESSE_POSTALE_DESTINATAIRE" : "DESIGNATION_DESTINATAIRE"])) throw new InvalidDataException();
            }
            else if (nom != "Sceau" && string.IsNullOrWhiteSpace(contexte.Greffe.GetValueOrDefault(nom.Replace(" ", ""))))
                throw new InvalidDataException();
        }
        var fusion = MoteurModelesHtml.Fabriquer(modele with { Corps=html }, FluxPiece(modele, blocs), contexte);
        string resultat = fusion.Corps;
        if (resultat.Contains("%%") || resultat.Contains("{~") || resultat.Contains("{¤"))
            return (new(Indisponible),null);
        foreach (var image in contexte.Elements.Values)
        {
            string source = modele.Dossier + "/" + image.NomFichier;
            if (!resultat.Contains(source, StringComparison.Ordinal)) continue;
            string type = Path.GetExtension(image.NomFichier).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "jpeg", ".gif" => "gif", ".png" => "png", _ => throw new InvalidDataException()
            };
            resultat = resultat.Replace(source, $"data:image/{type};base64,{Convert.ToBase64String(image.Octets)}", StringComparison.Ordinal);
        }
        // L'agent ne fournit que du texte. Il n'entre ni dans le HTML source, ni dans la fusion.
        for (int i=0;i<contenu.Length;i++)
            resultat = resultat.Replace(prefixe+i+"!", WebUtility.HtmlEncode(contenu[i]).ReplaceLineEndings("<br/>"), StringComparison.Ordinal);
        if (MoteurModelesHtml.Ansi.GetString(MoteurModelesHtml.Ansi.GetBytes(resultat)) != resultat)
            throw new InvalidDataException();
        var document = MoteurModelesHtml.Mhtml(modele,resultat,null,[]);
        return (new(null,version,resultat,modifiable && textes.Length>0 ? contenu : null),document);
    }
}

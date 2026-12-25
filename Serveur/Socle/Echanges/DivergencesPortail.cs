using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Runtime.Serialization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LE PORTAIL DES DIVERGENCES (service web d'Infogreffe ; lot 15 du plan-9ec7f16d, 24/12/2026). RIG v2 : BeDivergenceEdiEntrant.cs, BeDivergenceEdiSortant.cs et RigServiceWeb\BeDivergences.*.cs.
///
/// 1. LIRE : les signalements pas encore récupérés, page par page. Chacun devient le zip de RIG v2 (« BEDIV_3801_1234.zip ») et passe par <see cref="DivergencesBeneficiaires.RecevoirAsync"/>.
///    Le portail en est accusé (récupéré, ou en erreur avec le motif). Il ne présente plus un signalement accusé : un accusé dont la réponse se perd n'est donc pas refait.
/// 2. PRÉPARER : la décision du greffe (acceptée ou refusée, motif, commentaire) devient un flux et un fichier ; une divergence acceptée qui attend encore la société ouvre sa diligence et sa
///    première relance (BeDivergenceEdiSortant.ExtraireRig).
/// 3. RÉPONDRE : second interrupteur (<see cref="CleRepondre"/>). Après une réponse perdue, l'état du signalement est relu au portail avant tout nouvel envoi.
///
/// ÉTEINT tant que <see cref="CleGreffes"/> est vide. Une réponse impossible (motif sans code, refus sans motif) va au journal une fois par jour et reste à envoyer.
/// </summary>
public sealed class DivergencesPortail(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    private const string Racine = "Echanges:DivergencesPortail:";

    public const string NomTraitement = "echanges-divergences-portail", ChargeLire = "lire", ChargePreparer = "preparer", ChargeRepondre = "repondre", CleGreffes = Racine + "Greffes", CleAdresse = Racine + "Adresse",
        CleSignalements = Racine + "CheminSignalements", CleAccuse = Racine + "CheminAccuse", CleSuffixe = Racine + "Suffixe", CleLire = Racine + "Lire", CleRepondre = Racine + "Repondre", CleMinutes = Racine + "Minutes",
        CleAttente = Racine + "AttenteSecondes";

    /// <summary>Le jeton du greffe : un SECRET, dans le coffre de configuration.</summary>
    public static string CleJeton(string greffe) => $"{Racine}{greffe}:Jeton";

    private const string EnteteJeton = "X-Auth-Rbe-Token", TypeCorps = "application/merge-patch+json";
    private const int Recupere = 1, EnErreur = 2, Rejete = 3, Accepte = 4;   // eDivergenceStatut

    private readonly bool lit = Oui(configuration, CleLire), repond = Oui(configuration, CleRepondre);
    private readonly TimeSpan intervalle = TimeSpan.FromMinutes(int.TryParse(configuration[CleMinutes], NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m > 0 ? m : 30);
    private readonly ConcurrentDictionary<string, DateTime> dernier = new();
    private readonly ConcurrentDictionary<(string Greffe, DateOnly Jour), ConcurrentDictionary<int, bool>> refusees = new();
    private readonly bool verifie = Verifier(configuration);

    private static bool Oui(IConfiguration c, string cle) => string.Equals(c[cle]?.Trim(), "oui", StringComparison.OrdinalIgnoreCase);

    // Le serveur refuse de démarrer si on lui demande d'appeler le portail sans dire où.
    private static bool Verifier(IConfiguration c)
    {
        if (string.IsNullOrWhiteSpace(c[CleGreffes]) || !Oui(c, CleLire) && !Oui(c, CleRepondre)) return false;
        foreach (var cle in new[] { CleAdresse, CleSignalements, CleAccuse })
            if (string.IsNullOrWhiteSpace(c[cle])) throw new InvalidOperationException($"{CleGreffes} = « {c[CleGreffes]} » : {cle} doit être renseigné.");
        return true;
    }

    public override string Nom => NomTraitement;

    /// <summary>L'adresse du portail pour un greffe, et ses deux chemins.</summary>
    internal sealed record Portail(InpiApi Api, string Signalements, string Accuse, string Suffixe)
    {
        public static Portail Ouvrir(IConfiguration c, string greffe)
        {
            string Exiger(string cle) => c[cle] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : throw new InvalidOperationException($"{cle} doit être renseigné pour appeler le portail des divergences.");
            var attente = int.TryParse(c[CleAttente], NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : 5;
            return new(RecuperationInpi.AJeton("Le portail des divergences", CleAdresse, c[CleAdresse], EnteteJeton, Exiger(CleJeton(greffe)), TimeSpan.FromSeconds(attente)),
                "/" + Exiger(CleSignalements).Trim('/'), "/" + Exiger(CleAccuse).Trim('/'), c[CleSuffixe]?.Trim() ?? "");
        }

        public Task AccuserAsync(string id, string corps, CancellationToken ct) => Api.RepondreAsync(HttpMethod.Patch, $"{Accuse}/{id}{Suffixe}", corps, ct, TypeCorps);
    }

    /// <summary>BeDivergences.Json.cs, Acquittement : sans ordre déclaré, les champs vont par ordre alphabétique.</summary>
    [DataContract]
    internal sealed class Acquittement
    {
        [DataMember] public int status { get; set; }
        [DataMember] public string? statusLabel { get; set; }
        [DataMember] public int? statusCodeMotif { get; set; }
        [DataMember] public string? statusCommentaire { get; set; }
    }

    private ConcurrentDictionary<int, bool> RefuseesDuJour(string greffe)
    {
        var jour = DateOnly.FromDateTime(Maintenant());
        foreach (var ancien in refusees.Keys.Where(k => k.Jour != jour).ToList()) refusees.TryRemove(ancien, out _);
        return refusees.GetOrAdd((greffe, jour), _ => new());
    }

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var dues = new List<string>();
        var maintenant = Maintenant();
        var passage = verifie && (!dernier.TryGetValue(greffe.Code, out var le) || maintenant - le >= intervalle);
        if (passage) dernier[greffe.Code] = maintenant;
        if (passage && lit) dues.Add(ChargeLire);
        var deja = RefuseesDuJour(greffe.Code);
        await using (var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct))
            if ((await APreparerAsync(baseGreffe, ct)).Exists(id => !deja.ContainsKey(id))) dues.Add(ChargePreparer);
        if (passage && repond && (await AEnvoyerAsync(cn, greffe.Code, ct)).Count > 0) dues.Add(ChargeRepondre);
        return dues;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        switch (charge)
        {
            case ChargeLire: return lit ? await LireAsync(cn, Portail.Ouvrir(Configuration, greffe), greffe, ct) : [];
            case ChargeRepondre: return repond ? await RepondreAsync(cn, Portail.Ouvrir(Configuration, greffe), greffe, Maintenant, ct) : [];
            case ChargePreparer:
                await using (var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct))
                    return await PreparerAsync(baseGreffe, cn, greffe, Maintenant, RefuseesDuJour(greffe), ct);
            default: throw ChargeInconnue(charge);
        }
    }

    // ------------------------------------------------------------------------------------------------ LIRE

    internal static async Task<IReadOnlyList<string>> LireAsync(SqlConnection cn, Portail portail, string greffe, CancellationToken ct)
    {
        var erreurs = new List<string>();
        try
        {
            var vus = new HashSet<int>();
            var signalements = new List<JsonElement>();
            for (var page = 1; ; page++)
            {
                using var doc = JsonDocument.Parse(await portail.Api.TexteAsync($"{portail.Signalements}{portail.Suffixe}?status=0&page={page}&clerkCode={greffe}", ct));
                if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new InpiInjoignable("Liste du portail des divergences illisible.");
                // Une page déjà vue arrête aussi : un portail qui ignorerait « page » ne ferait pas tourner sans fin.
                var neufs = doc.RootElement.EnumerateArray().Where(e => vus.Add(e.GetProperty("id").GetInt32())).Select(e => e.Clone()).ToList();
                if (neufs.Count == 0) break;
                signalements.AddRange(neufs);
            }
            foreach (var e in signalements.OrderBy(e => e.GetProperty("id").GetInt32()))
            {
                var id = e.GetProperty("id").GetInt32().ToString(CultureInfo.InvariantCulture);
                try
                {
                    var (zip, motif) = await ArchiveAsync(portail, e, ct);
                    if (zip is not null)
                    {
                        var bilan = await DivergencesBeneficiaires.RecevoirAsync(cn, greffe, $"BEDIV_{greffe}_{id}.zip", zip, "portail des divergences", ct);
                        motif = bilan.Erreur == DivergencesBeneficiaires.DejaRecu ? null : bilan.Erreur;   // déjà reçu : il ne manquait que l'accusé
                    }
                    await portail.AccuserAsync(id, InpiReponses.Json(new Acquittement { status = motif is null ? Recupere : EnErreur, statusLabel = motif ?? "", statusCommentaire = motif ?? "" }), ct);
                    if (motif is not null) erreurs.Add($"Signalement {id} du portail des divergences, refusé : {motif}");
                }
                catch (InpiInjoignable x) { erreurs.Add($"Signalement {id} du portail des divergences, repris au prochain passage : {x.Message}"); }
            }
        }
        catch (Exception x) when (x is InpiInjoignable or JsonException or KeyNotFoundException or InvalidOperationException) { erreurs.Add($"Portail des divergences, greffe {greffe} : {x.Message}"); }
        return erreurs;
    }

    /// <summary>_CreateZipFile : le message et ses documents. Un document que le portail refuse, vide ou d'un autre type : le motif, pour l'accusé. Un portail injoignable : l'exception, on recommencera.</summary>
    private static async Task<(byte[]? Zip, string? Motif)> ArchiveAsync(Portail portail, JsonElement e, CancellationToken ct)
    {
        using var octets = new MemoryStream();
        using (var zip = new ZipArchive(octets, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Ecrire(string nom, byte[] contenu) { using var s = zip.CreateEntry(nom).Open(); s.Write(contenu); }
            var brut = new UTF8Encoding(false).GetBytes(InpiReponses.Formater(e.GetRawText()));
            Ecrire(DivergencesBeneficiaires.Message, brut);
            Ecrire(DivergencesBeneficiaires.Complet, brut);
            var rang = 0;
            foreach (var d in e.TryGetProperty("documents", out var liste) && liste.ValueKind == JsonValueKind.Array ? liste.EnumerateArray().ToList() : [])
            {
                rang++;
                string? T(string champ) => d.TryGetProperty(champ, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                // Le chemin vient du portail : jamais une autre adresse que la sienne.
                if (T("url") is not { } url || !url.StartsWith('/') || url.StartsWith("//", StringComparison.Ordinal)) return (null, $"Le document {rang} n'a pas d'adresse au portail.");
                (string? Nom, byte[] Octets) document;
                try { document = await portail.Api.DocumentAsync(url.Replace("/api/", "/", StringComparison.Ordinal), ct); }
                catch (InpiInjoignable x) when (x.Code is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.BadRequest) { return (null, $"Le document {rang} est refusé par le portail ({(int)x.Code})."); }
                var extension = Path.GetExtension(document.Nom ?? "");
                if (document.Octets.Length == 0) return (null, $"Le document {rang} est vide.");
                if (extension.ToUpperInvariant() is not (".PDF" or ".PNG" or ".JPG" or ".JPEG")) return (null, $"L'extension du document {rang} est invalide : PDF, PNG ou JPG attendus.");
                Ecrire($"pj_{rang}_{NomPropre(string.IsNullOrWhiteSpace(T("libelle")) ? Path.GetFileNameWithoutExtension(document.Nom!) : T("libelle")!)}{extension}", document.Octets);
            }
        }
        return (octets.ToArray(), null);
    }

    /// <summary>AmiString.ReplaceAccentsByLetters et NettoyageNomFichier, 80 caractères au plus.</summary>
    private static string NomPropre(string nom)
    {
        var sans = string.Concat(nom.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).Normalize(NormalizationForm.FormC);
        var propre = string.Concat(sans.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' ? '_' : c)).Trim();
        return propre.Length == 0 ? "document" : propre.Length > 80 ? propre[..80] : propre;
    }

    // ------------------------------------------------------------------------------------------------ PRÉPARER

    /// <summary>_DivergencesAExtraire : les décisions à dire au portail.</summary>
    internal static async Task<List<int>> APreparerAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT d.Id FROM rcs.Divergence d WHERE d.EtatTraitement = 'AEnvoyer' AND d.DateTraitement IS NULL AND d.EtatAvancement IN ('Accepte', 'Refuse')
              AND EXISTS (SELECT 1 FROM v2.DIVERGENCE_DEMAT m WHERE m.DIVDMT_ID_DIVER = d.Id) ORDER BY d.Id
            """, baseGreffe);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var ids = new List<int>();
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    /// <summary>Une décision à dire. <paramref name="Relance"/> : la nature de la diligence qu'elle ouvre, null si elle n'en ouvre pas ; <paramref name="ParLettre"/> : la lettre à la société est demandée.</summary>
    internal sealed record Decision(string Signalement, bool Acceptee, byte[] Corps, string Reference, int? Action, string? Relance, bool ParLettre);

    /// <summary>_CreateJsonReponse et la référence du flux. <see cref="InvalidDataException"/> : pourquoi elle ne part pas.</summary>
    internal static async Task<Decision> ComposerAsync(GesteEnCours g, int id, CancellationToken ct)
    {
        await using var r = await g.LireAsync("""
            SELECT TOP (1) ISNULL(RTRIM(m.DIVDMT_NUM_DIV), '') Numero, d.EtatAvancement, ISNULL(RTRIM(t.CodeInfogreffe), '') Motif, ISNULL(d.CommentaireMotif, '') Commentaire, ISNULL(s.NumeroGestion, '') Gestion, ISNULL(s.Siren, '') Siren,
                ISNULL(RTRIM(q.DMND_NUM_DEMANDE), '') Demande, ISNULL(i.Denomination, CONCAT(p.Patronyme, ' ', p.Prenoms)) Nom, d.IdAction, d.EstSansCourrier, d.Statut,
                CASE WHEN EXISTS (SELECT 1 FROM rcs.DivergenceDetail x WHERE x.IdDivergence = d.Id AND x.TypeDivergence = 'BE_DIV_ABS')
                      AND NOT EXISTS (SELECT 1 FROM rcs.BeneficiaireEffectif b WHERE b.IdDossier = d.IdDossier AND b.EstSupprime = 0)
                      AND NOT EXISTS (SELECT 1 FROM rcs.Action a JOIN rcs.Depot y ON y.Id = a.IdDepot JOIN rcs.ActeDepose z ON z.IdDepot = y.Id WHERE a.IdDossier = d.IdDossier AND y.CategorieDepot NOT IN ('B', 'K') AND (y.CategorieDepot = 'N' OR z.TypeActe = 'BEN'))
                     THEN 1 ELSE 0 END Absence, d.IdDemande
            FROM rcs.Divergence d JOIN v2.DIVERGENCE_DEMAT m ON m.DIVDMT_ID_DIVER = d.Id JOIN rcs.Dossier s ON s.Id = d.IdDossier LEFT JOIN rcs.MotifDivergence t ON t.Code = d.MotifDivergence
            LEFT JOIN v2.DEMANDE q ON q.DMND_ID_DMND = d.IdDemande LEFT JOIN rcs.InscritMoral i ON i.IdDossier = s.Id LEFT JOIN rcs.InscritPhysique p ON p.IdDossier = s.Id WHERE d.Id = @d ORDER BY m.DIVDMT_ID_DIVDMT DESC
            """, ct, new SqlParameter("@d", id));
        if (!await r.ReadAsync(ct)) throw new InvalidDataException("la divergence ou son signalement est introuvable.");
        string T(string c) => Convert.ToString(r[c], CultureInfo.InvariantCulture)!;
        var (numero, avancement, motif) = (T("Numero"), T("EtatAvancement"), T("Motif"));
        if (numero.Length == 0) throw new InvalidDataException("le numéro du signalement est vide.");
        var acceptee = avancement == "Accepte";
        int? code = motif.Length == 0 ? null : int.TryParse(motif, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : throw new InvalidDataException($"le code du motif au portail (« {motif} ») n'est pas un nombre.");
        if (!acceptee && code is null) throw new InvalidDataException("un refus doit avoir un motif connu du portail.");
        // File.WriteAllText(…, Encoding.UTF8) : la marque d'ordre en tête.
        byte[] corps = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(InpiReponses.Formater(InpiReponses.Json(new Acquittement { status = acceptee ? Accepte : Rejete, statusCodeMotif = code, statusCommentaire = T("Commentaire") })))];
        var reference = new ParametresV2().Fixer("NumSignalement", numero).Fixer("Dossier", T("Gestion")).Fixer("Siren", T("Siren")).Fixer("Demande", T("Demande")).Fixer("Deno", T("Nom").Trim()).Fixer("EtatFin", avancement).ToString();
        var relance = !acceptee || (bool)r["EstSansCourrier"] || Convert.ToInt32(r["Statut"], CultureInfo.InvariantCulture) == 2 ? null : Convert.ToInt32(r["Absence"], CultureInfo.InvariantCulture) == 1 ? "SDIVBE47" : "SDIVBE47-1";
        var (action, demande) = (r["IdAction"] as int?, r["IdDemande"] as int?);
        await r.CloseAsync();
        if (relance is not null && action is null) throw new InvalidDataException("la divergence acceptée n'a pas d'action au dossier : sa relance ne peut pas s'ouvrir.");
        var parLettre = false;
        if (relance is not null)
        {
            // RIG v2 cherche deux fois la même lettre (le recommandé « JLRAR » qu'il voulait lire en second ne l'est jamais) : la lettre demandée suffit à dire « A ».
            await using var l = await g.LireAsync("SELECT TOP (1) 1 FROM v2.DEMANDE_EDITION e JOIN v2.PARAMETRE_EDITION p ON p.PRMED_CODE_MAQUETTE = e.DMNED_CODE_MAQUETTE WHERE e.DMNED_ID_DMND = @q AND p.PRMED_CODE = @p", ct,
                new SqlParameter("@q", (object?)demande ?? DBNull.Value), new SqlParameter("@p", relance == "SDIVBE47" ? "LOT2_REL_DIVBE_47" : "LOT2_REGUL_BE_47_1"));
            parLettre = await l.ReadAsync(ct);
        }
        return new(numero, acceptee, corps, reference, action, relance, parLettre);
    }

    internal static async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection baseGreffe, SqlConnection cn, string greffe, Func<DateTime> maintenant, ConcurrentDictionary<int, bool>? refusees, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var id in (await APreparerAsync(baseGreffe, ct)).Where(id => refusees?.ContainsKey(id) != true))
        {
            ct.ThrowIfCancellationRequested();
            try { await UneAsync(baseGreffe, cn, greffe, id, maintenant(), ct); }
            catch (Exception e) when (e is InvalidDataException or SqlException)
            {
                if (refusees is not null) refusees[id] = true;
                erreurs.Add($"Divergence {id} du greffe {greffe}, réponse au portail impossible : {(e is SqlException sql ? $"SQL {sql.Number}" : e.Message)}");
            }
        }
        return erreurs;
    }

    /// <summary>ExtraireRig puis ConstruireFichier. Le fichier est validé d'abord : après une coupure, le même contenu déjà préparé, et non refusé, n'est pas préparé une seconde fois.</summary>
    private static async Task UneAsync(SqlConnection baseGreffe, SqlConnection cn, string greffe, int id, DateTime le, CancellationToken ct)
    {
        await using var txGreffe = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        var g = new GesteEnCours(baseGreffe, txGreffe, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), new Appelant(0, NomTraitement, NomTraitement, false, false, false), le, null!);
        // Prise d'abord : l'agent a pu la remettre en vigueur depuis la lecture de la liste.
        if (await g.EcrireAsync("UPDATE rcs.Divergence SET EtatTraitement = 'Envoye', DateTraitement = @le WHERE Id = @d AND EtatTraitement = 'AEnvoyer' AND DateTraitement IS NULL", ct, new SqlParameter("@le", le), new SqlParameter("@d", id)) == 0) return;
        var d = await ComposerAsync(g, id, ct);
        if (d.Relance is not null)
        {
            var diligence = await g.InsererAsync("rcs.Diligence", "Id", new Dictionary<string, object?>
            {
                ["IdActionRcs"] = d.Action, ["OrigineInformation"] = "G", ["NatureDiligence"] = d.Relance, ["MotifDiligence"] = "NP", ["EtatDiligence"] = "1", ["EtatRelance"] = "2"
            }, ct);
            var reglages = await RelancesRsurv.ReglagesAsync(g, d.Relance, 1, ct);
            await g.InsererAsync("rcs.Relance", "Id", new Dictionary<string, object?>
            {
                ["IdDiligence"] = diligence, ["NumeroOrdre"] = (short)1, ["Auteur"] = "3", ["Intervenant"] = "1", ["DateRelance"] = le, ["TypeRelance"] = d.ParLettre ? "A" : "S",
                ["DateLimite"] = RelancesRsurv.Limite(reglages.Delai, le.Date), ["EstFacturee"] = false
            }, ct);
        }
        await using (var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct))
        {
            if (!await FluxSortants.DejaPrepareAsync(cn, tx, DivergencesBeneficiaires.Code, greffe, id, d.Corps, ct))
            {
                var flux = await FluxSortants.EcrireAsync(cn, tx, DivergencesBeneficiaires.Code, greffe, id, EtatsFluxSortant.Extrait, d.Corps, "TXT", FluxEntrants.Couper(d.Reference, FluxEntrants.LongueurReference), null, le, ct);
                var issue = d.Acceptee ? "Accepte" : "Rejete";
                var fichier = await FluxSortants.InscrireFichierAsync(cn, tx, DivergencesBeneficiaires.Code, "TXT", issue, le, ct);
                await FluxSortants.FinirFichierAsync(cn, tx, fichier, $"BEDIV_{greffe}_{d.Signalement}_{issue}", d.Corps, null, [flux], le, ct);
            }
            await tx.CommitAsync(ct);
        }
        await txGreffe.CommitAsync(ct);
    }

    // ------------------------------------------------------------------------------------------------ RÉPONDRE

    private static async Task<List<(int Fichier, string Signalement, int Etat, bool Tente)>> AEnvoyerAsync(SqlConnection cn, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT f.Id, f.Nom, f.IdfCft, CASE WHEN t.IdFichier IS NULL THEN 0 ELSE 1 END FROM edi.FichierSortant f LEFT JOIN edi.Transport t ON t.IdFichier = f.Id
            WHERE f.CodeEdi = @edi AND f.Etat = @construit AND EXISTS (SELECT 1 FROM edi.FluxSortant x WHERE x.IdFichier = f.Id AND x.CodeGreffe = @g) ORDER BY f.Id
            """, cn);
        cmd.Parameters.AddWithValue("@edi", DivergencesBeneficiaires.Code);
        cmd.Parameters.AddWithValue("@construit", EtatsFichierSortant.Construit);
        cmd.Parameters.AddWithValue("@g", greffe);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lus = new List<(int, string, int, bool)>();
        while (await r.ReadAsync(ct)) lus.Add((r.GetInt32(0), r.GetString(1).Split('_')[2], r.GetString(2) == "Accepte" ? Accepte : Rejete, r.GetInt32(3) == 1));
        return lus;
    }

    internal static async Task<IReadOnlyList<string>> RepondreAsync(SqlConnection cn, Portail portail, string greffe, Func<DateTime> maintenant, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var f in await AEnvoyerAsync(cn, greffe, ct))
            try
            {
                if (f.Tente)
                {
                    using var doc = JsonDocument.Parse(await portail.Api.TexteAsync($"{portail.Signalements}/{f.Signalement}{portail.Suffixe}", ct));
                    if (doc.RootElement.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.Number && s.GetInt32() == f.Etat) { await InpiReponses.FinirAsync(cn, f.Fichier, null, maintenant(), ct); continue; }
                }
                if (await InpiReponses.ReserverAsync(cn, f.Fichier, f.Tente, portail.Accuse, maintenant(), ct) is not { } contenu) continue;   // un autre serveur s'en charge
                await portail.AccuserAsync(f.Signalement, contenu, ct);
                await InpiReponses.FinirAsync(cn, f.Fichier, null, maintenant(), ct);
            }
            catch (InpiInjoignable e) when (e.Code is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError and not (HttpStatusCode.TooManyRequests or HttpStatusCode.Unauthorized or HttpStatusCode.RequestTimeout))
            {
                await InpiReponses.FinirAsync(cn, f.Fichier, $"Refusé par le portail ({(int)e.Code}) : {e.Reponse}", maintenant(), ct);
                erreurs.Add($"Signalement {f.Signalement} : réponse refusée par le portail ({(int)e.Code}), motif sur le fichier {f.Fichier}.");
            }
            catch (Exception e) when (e is InpiInjoignable or JsonException) { erreurs.Add($"Signalement {f.Signalement} : réponse en suspens, {e.Message}"); }
        return erreurs;
    }
}

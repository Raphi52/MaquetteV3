using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LE REGISTRE NATIONAL DES GELS DES AVOIRS (EDI « GEL_AVOIRS », lot 6 du plan-30d57fd7, 25/12/2026) : la direction générale du Trésor publie la liste des personnes dont les avoirs sont gelés ; RIG v2
/// la télécharge depuis le 02/02/2026 (3 publications dans EDI_GREFFE_2025), une fois pour tous les greffes. SOURCE : Edi\DLL\EdiMetier\EdiGelAvoirs, Outils\DLL\RigServiceWeb\GelAvoirs.cs.
///   1. la date de la dernière publication ; la même que celle du registre gardé : rien à faire ;
///   2. sinon le registre entier, gardé tel qu'il a été reçu (edi.FluxEntrant, type JSON), avec sa date et son nombre de publications. Un échec garde l'ancien registre et dit son motif.
/// Lecture seule d'un service public : rien n'est envoyé. Éteint tant que « Echanges:GelAvoirs:Greffes » est vide ; les adresses sont celles de RIG_PARAMETRE (COMMUN_RIG, « GEL_AVOIRS »), à régler.
/// Aucun écran de RIG v2 ne lit encore ce registre, hors d'un écran de démonstration (PROC_DEMO, OPE_GEL_AVOIRS) : la V3 n'en offre pas non plus.
/// </summary>
public sealed class EchangeGelAvoirs(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string Code = "GEL_AVOIRS", Section = "Echanges:GelAvoirs", CleGreffes = Section + ":Greffes", CleAdresseDate = Section + ":AdresseDate", CleAdresseRegistre = Section + ":AdresseRegistre",
        CleAgent = Section + ":AgentNavigateur", CleHeure = Section + ":Heure", NomTraitement = "echanges-gel-avoirs", Charge = "telecharger";

    // Le registre entier pèse plusieurs dizaines de mégaoctets : RIG v2 lui laisse trente minutes.
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    public override string Nom => NomTraitement;

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var heure = Heure(CleHeure, new TimeSpan(3, 0, 0));
        return greffe.Code == (await ActifsAsync(ct)).FirstOrDefault() && Dans(local.TimeOfDay, heure, heure + TimeSpan.FromMinutes(30)) ? [Charge] : [];
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge != Charge) throw ChargeInconnue(charge);
        return await TelechargerAsync(cn, greffe, Exige(CleAdresseDate), Exige(CleAdresseRegistre), Configuration[CleAgent], Maintenant, ct) is { } erreur ? [erreur] : [];
    }

    private string Exige(string cle) => Configuration[cle] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : throw new InvalidOperationException($"{cle} est vide alors que {CleGreffes} nomme un greffe.");

    /// <summary>La publication gardée (la date du dernier registre reçu) ; null : aucune.</summary>
    internal static async Task<DateTime?> DernierePublicationAsync(SqlConnection commune, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) Reference FROM edi.FluxEntrant WHERE CodeEdi = @c AND Etat = @e ORDER BY Id DESC", commune);
        cmd.Parameters.AddWithValue("@c", Code);
        cmd.Parameters.AddWithValue("@e", EtatsFluxEntrant.Integre);
        return await cmd.ExecuteScalarAsync(ct) is string r && DateTime.TryParseExact(new ParametresV2(r).Lire("DatePublication"), Forme, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    private const string Forme = "dd/MM/yyyy HH:mm:ss";

    /// <summary>ExtraireRig : null si tout va bien (nouveau registre, ou rien de neuf), sinon le motif.</summary>
    internal static async Task<string?> TelechargerAsync(SqlConnection commune, string greffe, string adresseDate, string adresseRegistre, string? agent, Func<DateTime> maintenant, CancellationToken ct)
    {
        async Task<string> Lire(string adresse, string accepte)
        {
            using var demande = new HttpRequestMessage(HttpMethod.Get, adresse);
            demande.Headers.TryAddWithoutValidation("Accept", accepte);
            if (!string.IsNullOrWhiteSpace(agent)) demande.Headers.TryAddWithoutValidation("User-Agent", agent);
            using var reponse = await Http.SendAsync(demande, ct);
            var texte = await reponse.Content.ReadAsStringAsync(ct);
            return reponse.IsSuccessStatusCode ? texte : throw new HttpRequestException($"{(int)reponse.StatusCode} {FluxEntrants.Couper(texte, 200)}");
        }
        var (reference, etape) = (new ParametresV2(), "La date de dernière publication du registre n'a pas pu être récupérée");
        try
        {
            // Le service rend sa date entre guillemets selon l'en-tête accepté.
            var publiee = DateTime.Parse((await Lire(adresseDate, "text/plain")).Trim().Trim('"'), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            publiee = new DateTime(publiee.Ticks - publiee.Ticks % TimeSpan.TicksPerSecond);
            if (await DernierePublicationAsync(commune, ct) is { } gardee && publiee <= gardee) return null;
            reference.Fixer("DatePublication", publiee.ToString(Forme, CultureInfo.InvariantCulture));
            etape = "Le registre du gel des avoirs n'a pas pu être récupéré";
            var json = await Lire(adresseRegistre, "application/json");
            using var registre = JsonDocument.Parse(json);
            var publications = registre.RootElement.GetProperty("Publications").GetProperty("PublicationDetail").GetArrayLength();
            await FluxEntrants.InscrireFluxAsync(commune, null, Code, greffe, "JSON", EtatsFluxEntrant.Integre, Encoding.UTF8.GetBytes(json), null,
                reference.Fixer("Publications", publications.ToString(CultureInfo.InvariantCulture)).ToString(), null, maintenant(), ct);
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or FormatException or KeyNotFoundException or InvalidOperationException || e is TaskCanceledException && !ct.IsCancellationRequested)
        {
            var erreur = $"{etape} ({e.Message})";
            await FluxEntrants.InscrireFluxAsync(commune, null, Code, greffe, "JSON", EtatsFluxEntrant.ErreurIntegration, null, null, reference.ToString(), erreur, maintenant(), ct);
            return $"{Code} : {erreur}";
        }
    }
}

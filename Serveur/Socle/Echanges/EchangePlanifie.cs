using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// UN ÉCHANGE PLANIFIÉ (lot 14 du plan-9ec7f16d, 23/12/2026) : ce que les échanges de ce lot ont en commun. Une ITachePlanifiee et l'ITraitementDeFond du même
/// nom, comme EnvoiAvisRcsBanqueDeFrance.cs : éteint tant que la clé <paramref name="cleGreffes"/> est vide ; un greffe injoignable ou une ligne en échec va au
/// journal technique sans arrêter les autres. Un échange dit seulement ce qui est dû (<see cref="DuesAsync"/>) et comment le faire (<see cref="JouerAsync"/>).
/// </summary>
public abstract class EchangePlanifie(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision,
                                      IConfiguration configuration, string cleGreffes, TimeProvider? horloge) : ITraitementDeFond, ITachePlanifiee, ITraitementHoraire
{
    private readonly TimeProvider temps = horloge ?? TimeProvider.System;
    private readonly string[] greffes = [.. (configuration[cleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    protected CatalogueGreffes Catalogue => catalogue;
    protected IConfiguration Configuration => configuration;

    /// <summary>L'heure du serveur : elle date les flux et les fichiers (un banc la choisit).</summary>
    protected DateTime Maintenant() => temps.GetLocalNow().DateTime;

    public abstract string Nom { get; }

    string ITachePlanifiee.Traitement => Nom;

    /// <summary>Le greffe est-il actif pour cet échange ? Une clé vide : aucun.</summary>
    public virtual bool EstActif(string code) => greffes.Contains("*") || greffes.Contains(code, StringComparer.OrdinalIgnoreCase);

    protected bool EstAllume => greffes.Length > 0;

    /// <summary>Les greffes actifs dont la base V3 existe, dans l'ordre de leur code (EDI_SORTANT_GREFFE, ORDER BY EDSOGR_CODE_GREFFE : EdiSortant.cs:68-71).</summary>
    protected async Task<List<string>> ActifsAsync(CancellationToken ct)
        => [.. (await catalogue.ListerAsync(ct)).Where(f => f.BaseV3CreeeLe is not null && EstActif(f.Code)).Select(f => f.Code).Order(StringComparer.Ordinal)];

    /// <summary>Un dossier de la configuration, obligatoire dès qu'un greffe est actif : le serveur refuse de démarrer sans lui.</summary>
    protected string? Dossier(string cle)
    {
        var dossier = configuration[cle];
        if (string.IsNullOrWhiteSpace(dossier) && EstAllume)
            throw new InvalidOperationException($"{cleGreffes} = « {configuration[cleGreffes]} » : {cle} doit dire où sont les fichiers.");
        return string.IsNullOrWhiteSpace(dossier) ? null : dossier.Trim();
    }

    protected TimeSpan Heure(string cle, TimeSpan defaut)
    {
        var brut = configuration[cle];
        var h = defaut;
        if (!string.IsNullOrWhiteSpace(brut) && (!TimeSpan.TryParseExact(brut.Trim(), @"h\:mm", CultureInfo.InvariantCulture, out h) || h >= TimeSpan.FromDays(1)))
            throw new InvalidOperationException($"{cle} = « {brut} » : une heure « hh:mm » est attendue.");
        horaires[cle.Split(':')[^1]] = h;
        return h;
    }

    private readonly SortedDictionary<string, TimeSpan> horaires = new(StringComparer.Ordinal);

    /// <summary>Les heures que l'échange a lues, sous le nom de leur réglage ; sans heure, il passe dès qu'il y a de quoi.</summary>
    public string Horaire => horaires.Count == 0 ? "dès qu'il y a quelque chose à faire" : string.Join(", ", horaires.Select(h => $"{h.Key} {h.Value:hh\\:mm}"));

    /// <summary>De <paramref name="debut"/> à <paramref name="fin"/> exclue, en passant minuit si la fin est plus tôt.</summary>
    protected static bool Dans(TimeSpan t, TimeSpan debut, TimeSpan fin) => debut <= fin ? t >= debut && t < fin : t >= debut || t < fin;

    /// <summary>Les charges dues à ce greffe actif, à l'heure <paramref name="local"/> du greffe.</summary>
    protected abstract Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct);

    /// <summary>Fait la charge ; rend les erreurs à journaliser (la V2 les envoie par courriel à l'administrateur de l'EDI).</summary>
    protected abstract Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct);

    public async Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null) return [];
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(maintenantUtc, DateTimeKind.Utc),
            TimeZoneInfo.FindSystemTimeZoneById(greffe.Fuseau ?? "Romance Standard Time"));
        await using var cn = await commune.OuvrirAsync(ct);
        return await DuesAsync(greffe, cn, local, ct);
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        if (!EstActif(greffe)) return;
        try
        {
            await using var cn = await commune.OuvrirAsync(ct);
            foreach (var erreur in await JouerAsync(greffe, element.Charge ?? "", cn, ct))
                await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site,
                    $"traitement {Nom}", null, erreur, null, DateTime.UtcNow), CancellationToken.None);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // On ne lève pas : le moteur arrêterait l'échange de TOUS les greffes ; le passage suivant du planificateur le redéposera.
            await journal.EcrireAsync(ErreurAEcrire.Depuis(e, Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, element.CodeGreffe, null,
                supervision.Site, $"traitement {Nom}"), CancellationToken.None);
        }
    }

    protected InvalidOperationException ChargeInconnue(string charge) => new($"Charge inconnue pour {Nom} : « {charge} ».");
}

using System.Globalization;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES AVIS RCS DE LA BANQUE DE FRANCE, LE SOIR (lot 3 du plan-72560f4a) : planifies comme le controle de nuit de la recopie
/// (Serveur\Recopie\ComparaisonNocturne.cs : une ITachePlanifiee et l'ITraitementDeFond du meme nom, sans second planificateur).
///
/// La V2 extrait puis construit vers 20 h (EDI_GREFFE_2025 : 378 fichiers sur 388 entre 20 h et 21 h). La V3, pour chaque greffe
/// ACTIF : « extraire » est du a partir de <see cref="CleHeure"/> (20:00 heure du greffe) s'il a des avis a envoyer ; « construire »
/// a partir de <see cref="CleHeureFichier"/> (20:05) s'il a des flux extraits -- la construction prend ceux de TOUS les greffes
/// actifs, un seul fichier comme la V2 ; le passage d'un autre greffe ne trouve ensuite plus rien. Jusqu'a <see cref="CleFin"/>
/// (06:00) : un soir manque (serveur arrete) est rattrape dans la nuit.
///
/// ACTIF : seulement les greffes de <see cref="CleGreffes"/> (« 3801,6901 », ou « * » pour tous ceux du catalogue). Vide (defaut) :
/// rien ne part. Tant que la V2 d'un greffe envoie encore ses avis, la V3 ne doit pas les prendre : elle les marquerait
/// « envoyes », la recopie le dirait a la V2, et personne ne les enverrait (la V3 n'envoie pas : elle depose le fichier dans
/// <see cref="CleDossierSortie"/>, que l'envoi CFT reste a prendre). On active un greffe le jour ou sa base V2 est coupee.
/// </summary>
public sealed class EnvoiAvisRcsBanqueDeFrance(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision,
                                               IConfiguration configuration, ILogger<EnvoiAvisRcsBanqueDeFrance> log) : ITraitementDeFond, ITachePlanifiee
{
    public const string NomTraitement = "echanges-bdf-rcs";

    public const string ChargeExtraire = "extraire", ChargeConstruire = "construire";

    /// <summary>Les greffes dont la V3 envoie les avis : codes separes par des virgules, ou « * ». Vide : aucun.</summary>
    public const string CleGreffes = "Echanges:BanqueDeFrance:Greffes";

    /// <summary>L'heure du greffe a partir de laquelle on extrait (« hh:mm », 20:00 par defaut, comme la V2).</summary>
    public const string CleHeure = "Echanges:BanqueDeFrance:Heure";

    /// <summary>L'heure a partir de laquelle on construit le fichier (20:05 par defaut : apres les extractions de tous les greffes).</summary>
    public const string CleHeureFichier = "Echanges:BanqueDeFrance:HeureFichier";

    /// <summary>L'heure du greffe ou l'on cesse de rattraper la soiree (06:00 par defaut).</summary>
    public const string CleFin = "Echanges:BanqueDeFrance:Fin";

    /// <summary>Le partenaire CFT inscrit sur le fichier (FB29 par defaut, celui de la V2).</summary>
    public const string CleIdfCft = "Echanges:BanqueDeFrance:IdfCft";

    /// <summary>Le dossier ou les fichiers construits sont deposes (commun a tous les echanges). Obligatoire des qu'un greffe est actif.</summary>
    public const string CleDossierSortie = "Echanges:DossierSortie";

    public string Nom => NomTraitement;

    string ITachePlanifiee.Traitement => NomTraitement;

    private readonly string[] greffes = [.. (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    private readonly TimeSpan heure = Heure(configuration[CleHeure], CleHeure, new TimeSpan(20, 0, 0));
    private readonly TimeSpan heureFichier = Heure(configuration[CleHeureFichier], CleHeureFichier, new TimeSpan(20, 5, 0));
    private readonly TimeSpan fin = Heure(configuration[CleFin], CleFin, new TimeSpan(6, 0, 0));
    private readonly string idfCft = string.IsNullOrWhiteSpace(configuration[CleIdfCft]) ? AvisRcsBanqueDeFrance.IdfCftParDefaut : configuration[CleIdfCft]!.Trim();
    private readonly string? dossierSortie = DossierSortie(configuration);

    private static string? DossierSortie(IConfiguration configuration)
    {
        var dossier = configuration[CleDossierSortie];
        if (string.IsNullOrWhiteSpace(dossier) && !string.IsNullOrWhiteSpace(configuration[CleGreffes]))
            throw new InvalidOperationException($"{CleGreffes} = « {configuration[CleGreffes]} » : {CleDossierSortie} doit dire ou deposer les fichiers construits.");
        return string.IsNullOrWhiteSpace(dossier) ? null : dossier.Trim();
    }

    private static TimeSpan Heure(string? brut, string cle, TimeSpan defaut)
    {
        if (string.IsNullOrWhiteSpace(brut)) return defaut;
        if (!TimeSpan.TryParseExact(brut.Trim(), @"h\:mm", CultureInfo.InvariantCulture, out var h) || h >= TimeSpan.FromDays(1))
            throw new InvalidOperationException($"{cle} = « {brut} » : une heure « hh:mm » est attendue.");
        return h;
    }

    /// <summary>Le greffe est-il actif pour cet echange ?</summary>
    public bool EstActif(string code) => greffes.Contains("*") || greffes.Contains(code, StringComparer.OrdinalIgnoreCase);

    /// <summary>De <paramref name="debut"/> a <paramref name="finFenetre"/> exclue, en passant minuit si la fin est plus tot.</summary>
    private static bool Dans(TimeSpan t, TimeSpan debut, TimeSpan finFenetre)
        => debut <= finFenetre ? t >= debut && t < finFenetre : t >= debut || t < finFenetre;

    public async Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null) return [];
        var tz = TimeZoneInfo.FindSystemTimeZoneById(greffe.Fuseau ?? "Romance Standard Time");
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(maintenantUtc, DateTimeKind.Utc), tz).TimeOfDay;
        var charges = new List<string>();
        if (Dans(local, heure, fin))
        {
            await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe.Code, ct);
            if (await AvisRcsBanqueDeFrance.AvisAExtraireAsync(baseGreffe, ct)) charges.Add(ChargeExtraire);
        }
        if (Dans(local, heureFichier, fin))
        {
            await using var cn = await commune.OuvrirAsync(ct);
            if ((await FluxSortants.AReunirAsync(cn, null, AvisRcsBanqueDeFrance.CodeEdi, [greffe.Code], ct)).Count > 0) charges.Add(ChargeConstruire);
        }
        return charges;
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        try
        {
            await using var cn = await commune.OuvrirAsync(ct);
            IReadOnlyList<string> erreurs;
            if (element.Charge == ChargeExtraire)
            {
                await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
                var bilan = await AvisRcsBanqueDeFrance.ExtraireAsync(baseGreffe, cn, greffe, () => DateTime.Now, ct);
                log.LogInformation("Banque de France, greffe {Greffe} : {Extraits} avis RCS extraits sur {AExtraire}", greffe, bilan.Extraits, bilan.AExtraire);
                erreurs = bilan.Erreurs;
            }
            else if (element.Charge == ChargeConstruire)
            {
                var actifs = (await catalogue.ListerAsync(ct)).Where(f => f.BaseV3CreeeLe is not null && EstActif(f.Code)).Select(f => f.Code).ToList();
                var fichier = await AvisRcsBanqueDeFrance.ConstruireAsync(cn, actifs, catalogue.OuvrirBaseV3Async, dossierSortie, idfCft, () => DateTime.Now, ct);
                if (fichier is { Flux: > 0 })
                    log.LogInformation("Banque de France : fichier {Nom} construit ({Flux} avis), depose dans {Chemin}", fichier.Nom, fichier.Flux, fichier.Chemin);
                erreurs = fichier?.Erreurs ?? [];
            }
            else throw new InvalidOperationException($"Charge inconnue pour {NomTraitement} : « {element.Charge} » (attendu « {ChargeExtraire} » ou « {ChargeConstruire} »).");

            // Un avis en echec n'arrete pas les autres : la V2 le journalise et l'envoie par courriel a l'administrateur de l'EDI
            // (FluxSortant._SetErreur, EdiTools\FluxSortant.cs:145-162) ; la V3 l'ecrit au journal technique, que la supervision alerte.
            foreach (var erreur in erreurs)
                await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site,
                    $"traitement {NomTraitement}", null, erreur, null, DateTime.UtcNow), CancellationToken.None);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Un greffe ne repond pas : on ne leve pas, sinon le moteur arreterait l'echange de TOUS les greffes ; le passage
            // suivant du planificateur le redeposera.
            await journal.EcrireAsync(ErreurAEcrire.Depuis(e, Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, element.CodeGreffe, null,
                supervision.Site, $"traitement {NomTraitement}"), CancellationToken.None);
        }
    }
}

using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES ECHANGES AVEC INFOGREFFE, planifies comme les commandes web (InfogreffeCommandes.cs). Pour un greffe ACTIF : « recevoir » les retours de son dossier (ranges dans
/// « Traités » ou « Rejetés »), « composer » les Kbis des dossiers changes, « extraire » et « construire » les index a envoyer, « accuser » les fichiers recus. Les actes partent une fois par nuit, a partir de
/// <see cref="CleHeure"/> (03:00, l'heure de RIG v2) ; les pieces judiciaires au fil de la journee ; les Kbis le soir, a partir de <see cref="CleHeureKbis"/> (20:00).
/// ETEINT PAR DEFAUT : <see cref="CleGreffes"/> vide, rien n'est lu ni ecrit. RIEN N'EST ENVOYE : les fichiers sont deposes dans Echanges:DossierSortie.
/// </summary>
public sealed class EchangesInfogreffe(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, ILogger<EchangesInfogreffe> log,
                                       TimeProvider? horloge = null) : ITraitementDeFond, ITachePlanifiee
{
    private readonly TimeProvider temps = horloge ?? TimeProvider.System;

    public const string NomTraitement = "echanges-infogreffe";

    public const string ChargeRecevoir = "recevoir", ChargeAccuser = "accuser", ChargeComposer = "composer kbis", PrefixeEnvoyer = "envoyer ";

    /// <summary>Les greffes dont la V3 echange avec Infogreffe : codes separes par des virgules, ou « * ». Vide : aucun.</summary>
    public const string CleGreffes = "Echanges:Infogreffe:TransmissionsGreffes";

    /// <summary>Le dossier des retours, a part de celui des commandes (Echanges:Infogreffe:DossierReception), qui refuse tout ce qui n'est pas une commande.</summary>
    public const string CleDossierRetours = "Echanges:Infogreffe:DossierRetours";

    public const string CleSchemas = "Echanges:Infogreffe:Schemas", CleHeure = "Echanges:Infogreffe:HeureActes", SchemasParDefaut = @"\\ged2\Schema_RIG_XSD$";

    /// <summary>Les Kbis XML : l'heure du soir, puis ce que RIG v2 garde dans PARAMETRAGE (KBISXML_VERSION_SCHEMA, KBISXML_SCHEMA_XSD). Vides : les valeurs de tous les greffes le 17/02/2026.</summary>
    public const string CleHeureKbis = "Echanges:Infogreffe:HeureKbis", CleVersionKbis = "Echanges:Infogreffe:KbisVersionSchema", CleSchemaKbis = "Echanges:Infogreffe:KbisSchema";

    /// <summary>La nuit des actes finit a six heures : un serveur rallume dans la journee n'envoie pas l'index de la nuit passee en plein travail.</summary>
    private static readonly TimeSpan FinNuit = new(6, 0, 0);

    private static readonly string[] Index = [TransmissionsInfogreffe.CodeRcs, TransmissionsInfogreffe.CodeJudiciaire, TransmissionsInfogreffe.CodeDecision,
        TransmissionsInfogreffe.CodeKbis, TransmissionsInfogreffe.CodeNonInscrits, TransmissionsInfogreffe.CodeComptesClients];

    /// <summary>Le jour ou les Kbis de chaque greffe ont ete composes : une fois par soir. Un serveur relance le refait, sans effet : un Kbis inchange n'en cree pas un second.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> composes = new(StringComparer.OrdinalIgnoreCase);

    public string Nom => NomTraitement;

    string ITachePlanifiee.Traitement => NomTraitement;

    private readonly string[] greffes = [.. (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    public bool EstActif(string code) => greffes.Contains("*") || greffes.Contains(code, StringComparer.OrdinalIgnoreCase);

    private string Exige(string cle) => configuration[cle] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim()
        : throw new InvalidOperationException($"{cle} est vide alors que {CleGreffes} = « {configuration[CleGreffes]} » (traitements.md, ligne EdiGEIDEDeCIx).");

    private string Schemas => string.IsNullOrWhiteSpace(configuration[CleSchemas]) ? SchemasParDefaut : configuration[CleSchemas]!.Trim();

    private DateTime Maintenant() => temps.GetLocalNow().DateTime;

    /// <summary>Les codes Extelia du greffe, les memes que pour ses commandes ; sans defaut : ils viennent de la base EDI de RIG v2.</summary>
    public GreffeInfogreffe Codes(string greffe) => new(Exige($"Echanges:Infogreffe:{greffe}:CodeClient"), Exige($"Echanges:Infogreffe:{greffe}:CodeAbonne"), Exige($"Echanges:Infogreffe:{greffe}:CodeGreffeExtelia"));

    private List<string> EnAttente(string greffe)
    {
        var (dossier, codes) = (Exige(CleDossierRetours), Codes(greffe));
        return !Directory.Exists(dossier) ? [] : [.. Directory.EnumerateFiles(dossier, $"C{codes.CodeClient}A{codes.CodeAbonne}*.xml", SearchOption.TopDirectoryOnly).Order(StringComparer.OrdinalIgnoreCase)];
    }

    private static DateTime HeureDuGreffe(FicheGreffe greffe, DateTime maintenantUtc)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(maintenantUtc, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById(greffe.Fuseau ?? "Romance Standard Time"));

    private bool EstPassee(string cle, int defaut, TimeSpan heure)
        => heure >= (string.IsNullOrWhiteSpace(configuration[cle]) ? new TimeSpan(defaut, 0, 0) : TimeSpan.ParseExact(configuration[cle]!.Trim(), @"h\:mm", CultureInfo.InvariantCulture));

    /// <summary>A l'heure du greffe : les actes la nuit, les Kbis le soir, les pieces judiciaires a toute heure.</summary>
    private bool EstLHeure(string edi, TimeSpan heure) => edi switch
    {
        TransmissionsInfogreffe.CodeRcs => heure < FinNuit && EstPassee(CleHeure, 3, heure),
        TransmissionsInfogreffe.CodeKbis or TransmissionsInfogreffe.CodeNonInscrits or TransmissionsInfogreffe.CodeComptesClients => EstPassee(CleHeureKbis, 20, heure),
        _ => true,
    };

    private ReglagesKbis Kbis()
    {
        var defaut = new ReglagesKbis();
        string Ou(string cle, string valeur) => string.IsNullOrWhiteSpace(configuration[cle]) ? valeur : configuration[cle]!.Trim();
        return defaut with { VersionSchema = Ou(CleVersionKbis, defaut.VersionSchema), Schema = Ou(CleSchemaKbis, defaut.Schema) };
    }

    public async Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null) return [];
        var charges = new List<string>();
        if (EnAttente(greffe.Code).Count > 0) charges.Add(ChargeRecevoir);
        await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        await using var cn = await commune.OuvrirAsync(ct);
        var local = HeureDuGreffe(greffe, maintenantUtc);
        if (EstLHeure(TransmissionsInfogreffe.CodeKbis, local.TimeOfDay) && composes.GetValueOrDefault(greffe.Code) != Maintenant().Date
            && (await TransmissionsInfogreffe.KbisAComposerAsync(baseGreffe, Maintenant(), ct)).Count > 0) charges.Add(ChargeComposer);
        foreach (var edi in Index)
            if (EstLHeure(edi, local.TimeOfDay)
                && ((await TransmissionsInfogreffe.AExtraireAsync(baseGreffe, edi, Maintenant(), ct, cn, greffe.Code)).Count > 0 || (await FluxSortants.AReunirAsync(cn, null, edi, [greffe.Code], ct)).Count > 0))
                charges.Add(PrefixeEnvoyer + edi);
        if ((await TransmissionsInfogreffe.SansAccuseAsync(cn, Codes(greffe.Code), ct)).Count > 0) charges.Add(ChargeAccuser);
        return charges;
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        try
        {
            if (!EstActif(greffe)) return;
            var (codes, sortie) = (Codes(greffe), Exige(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie));
            await using var cn = await commune.OuvrirAsync(ct);
            await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
            var erreurs = new List<string>();
            if (element.Charge == ChargeRecevoir) erreurs.AddRange(await RecevoirAsync(cn, baseGreffe, greffe, codes, ct));
            else if (element.Charge == ChargeAccuser) Deposes(await TransmissionsInfogreffe.AccuserAsync(cn, commune.OuvrirAsync, greffe, codes, Schemas, sortie, Maintenant, ct));
            else if (element.Charge == ChargeComposer)
            {
                using var euid = RechercheEuidInfogreffe.Depuis(configuration);
                var bilan = await TransmissionsInfogreffe.ComposerKbisAsync(baseGreffe, greffe, Kbis(), Schemas, Maintenant, ct, euid);
                composes[greffe] = Maintenant().Date;
                log.LogInformation("Kbis, greffe {Greffe} : {Examines} dossiers examinés, {Nouveaux} Kbis nouveaux, {Inchanges} inchangés, {Invalides} refusés par le schéma", greffe, bilan.Examines, bilan.Nouveaux, bilan.Inchanges, bilan.Invalides);
                erreurs.AddRange(bilan.Erreurs);
            }
            else if (element.Charge is { } charge && Index.FirstOrDefault(e => charge == PrefixeEnvoyer + e) is { } edi)
            {
                var bilan = await TransmissionsInfogreffe.ExtraireAsync(baseGreffe, cn, greffe, codes, edi, Schemas, Maintenant, ct, Kbis());
                log.LogInformation("Infogreffe, greffe {Greffe}, {Edi} : {Extraits} extraits sur {AExtraire}", greffe, edi, bilan.Extraits, bilan.AExtraire);
                erreurs.AddRange(bilan.Erreurs);
                Deposes(await TransmissionsInfogreffe.ConstruireAsync(cn, commune.OuvrirAsync, greffe, codes, edi, Schemas, sortie, Maintenant, ct));
            }
            else throw new InvalidOperationException($"Charge inconnue pour {NomTraitement} : « {element.Charge} ».");

            void Deposes(IReadOnlyList<FichierInfogreffeConstruit> fichiers)
            {
                foreach (var f in fichiers)
                    if (f.Erreur is null) log.LogInformation("Infogreffe : {Nom} construit ({Flux} flux), déposé dans {Chemin}, non envoyé", f.Nom, f.Flux, f.Chemin);
                    else erreurs.Add($"Le fichier {f.Nom} n'est pas déposé : {f.Erreur}");
            }
            foreach (var erreur in erreurs)
                await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site,
                    $"traitement {NomTraitement}", null, erreur, null, DateTime.UtcNow), CancellationToken.None);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            await journal.EcrireAsync(ErreurAEcrire.Depuis(e, Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, element.CodeGreffe, null,
                supervision.Site, $"traitement {NomTraitement}"), CancellationToken.None);
        }
    }

    /// <summary>Recoit chaque retour du dossier, puis le range : « Traités » (recu, ou deja recu), « Rejetés » (refuse). Rend ce qui est a dire.</summary>
    private async Task<IReadOnlyList<string>> RecevoirAsync(SqlConnection cn, SqlConnection baseGreffe, string greffe, GreffeInfogreffe codes, CancellationToken ct)
    {
        var aDire = new List<string>();
        foreach (var chemin in EnAttente(greffe))
        {
            ct.ThrowIfCancellationRequested();
            var bilan = await TransmissionsInfogreffe.RecevoirAsync(cn, baseGreffe, greffe, codes, Path.GetFileName(chemin), await File.ReadAllBytesAsync(chemin, ct), chemin, Schemas, Maintenant(), ct);
            if (bilan.DejaRecu) log.LogInformation("Infogreffe : {Nom} déjà reçu (fichier {Id}), rien n'est refait", bilan.Fichier, bilan.IdFichier);
            aDire.AddRange(bilan.Erreurs);
            var rangement = Path.Combine(Path.GetDirectoryName(chemin)!, bilan.EstRefuse ? DematControlePieces.DossierRejetes : DematControlePieces.DossierTraites);
            Directory.CreateDirectory(rangement);
            var destination = Path.Combine(rangement, bilan.Fichier);
            File.Move(chemin, File.Exists(destination) ? destination + "." + Guid.NewGuid().ToString("N") : destination);
        }
        return aDire;
    }
}

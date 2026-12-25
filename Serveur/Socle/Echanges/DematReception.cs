using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES DEPOTS DEMATERIALISES RECUS, AU FIL DE LA JOURNEE (lot 8 du plan-e9308773) : planifies comme les avis RCS de la Banque de France
/// (EnvoiAvisRcsBanqueDeFrance.cs : une ITachePlanifiee et l'ITraitementDeFond du meme nom).
///
/// La V2 recoit et integre en continu (EDI_GREFFE_2025 : un depot INPI_DCA recu a 17:10 est integre a 17:14, l'automate passant tous les
/// quarts d'heure). La V3, pour chaque greffe ACTIF, a chaque passage du planificateur :
///   - « recevoir » est du si le dossier de reception a un fichier de ce greffe : les comptes annuels de l'INPI (<see cref="SousDossierDca"/>,
///     « 3801_DCA_*.zip ») et les reponses du controle des pieces (<see cref="SousDossierControle"/>, « 3801_*.json ») ; un fichier traite va
///     dans « Traités », un fichier refuse dans « Rejetés » (eTypeDirectoryPjControle de la V2) ;
///   - « integrer » est du s'il a des flux recus a integrer (DematComptesAnnuels, DematControlePieces).
/// La V3 ne va pas chercher les depots chez l'INPI et ne lui acquitte rien (aucun envoi) : ils doivent etre deposes dans le dossier.
///
/// ACTIF : seulement les greffes de <see cref="CleGreffes"/> (« 3801 », ou « * »). Vide (defaut) : rien n'est pris. Tant que la V2 d'un
/// greffe recoit encore ses depots, la V3 ne doit pas les integrer aussi (deux demandes pour un depot) : on active un greffe le jour ou
/// sa base V2 est coupee.
/// </summary>
public sealed class DematReception(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal,
                                   ReglagesSupervision supervision, IConfiguration configuration, ILogger<DematReception> log)
    : ITraitementDeFond, ITachePlanifiee
{
    public const string NomTraitement = "echanges-demat";

    public const string ChargeRecevoir = "recevoir", ChargeIntegrer = "integrer";

    /// <summary>Les greffes dont la V3 recoit les depots dematerialises : codes separes par des virgules, ou « * ». Vide : aucun.</summary>
    public const string CleGreffes = "Echanges:Demat:Greffes";

    /// <summary>Le dossier ou les fichiers recus sont deposes (un sous-dossier par EDI). Obligatoire des qu'un greffe est actif.</summary>
    public const string CleDossierReception = "Echanges:Demat:DossierReception";

    /// <summary>Le dossier des pieces des depots (un sous-dossier par greffe, puis par ligne DEMAT_DCA : le partage INTEGRATION_BILANS_DEMAT$ de
    /// la V2). Obligatoire des qu'un greffe est actif.</summary>
    public const string CleDossierPieces = "Echanges:Demat:DossierPieces";

    public const string SousDossierDca = DematComptesAnnuels.CodeEdi, SousDossierControle = DematControlePieces.CodeEdi;

    public string Nom => NomTraitement;

    string ITachePlanifiee.Traitement => NomTraitement;

    private readonly string[] greffes = [.. (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    private readonly string[] formalites = (configuration[InpiFormalites.CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private readonly string[] actes = (configuration[DematActes.CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private bool RecoitActes(string code) => EstActif(code) && (actes.Contains("*") || actes.Contains(code));
    private readonly string[] mandataires = (configuration[DematMandataires.CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private bool RecoitMandataires(string code) => EstActif(code) && (mandataires.Contains("*") || mandataires.Contains(code));
    private readonly string[] notifications = (configuration[NotificationsGreffes.CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private bool RecoitNotifications(string code) => EstActif(code) && (notifications.Contains("*") || notifications.Contains(code));
    private readonly string[] divergences = (configuration[DivergencesBeneficiaires.CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private bool RecoitDivergences(string code) => EstActif(code) && (divergences.Contains("*") || divergences.Contains(code));
    private bool RecoitFormalites(string code) => EstActif(code) && (formalites.Contains("*") || formalites.Contains(code));
    private readonly DeclarationsDibe? declarations = DeclarationsDibe.Ouvrir(configuration);
    private readonly string? dossierReception = Dossier(configuration, CleDossierReception);
    private readonly string? dossierPieces = Dossier(configuration, CleDossierPieces);

    private static string? Dossier(IConfiguration configuration, string cle)
    {
        var dossier = configuration[cle];
        if (string.IsNullOrWhiteSpace(dossier) && !string.IsNullOrWhiteSpace(configuration[CleGreffes]))
            throw new InvalidOperationException($"{CleGreffes} = « {configuration[CleGreffes]} » : {cle} doit dire où sont les fichiers.");
        return string.IsNullOrWhiteSpace(dossier) ? null : dossier.Trim();
    }

    /// <summary>Le greffe est-il actif pour la reception des depots dematerialises ?</summary>
    public bool EstActif(string code) => greffes.Contains("*") || greffes.Contains(code, StringComparer.OrdinalIgnoreCase);

    /// <summary>Les fichiers recus de ce greffe en attente dans le dossier de reception (zips de l'INPI, puis reponses du controle).</summary>
    public IReadOnlyList<string> FichiersEnAttente(string greffe)
    {
        if (dossierReception is null) return [];
        static IEnumerable<string> Lister(string dossier, string motif)
            => Directory.Exists(dossier) ? Directory.EnumerateFiles(dossier, motif, SearchOption.TopDirectoryOnly).Order(StringComparer.OrdinalIgnoreCase) : [];
        return [.. Lister(Path.Combine(dossierReception, SousDossierDca), greffe + "_DCA_*.zip"),
                .. Lister(Path.Combine(dossierReception, DematComptesAnnuels.CodeMaj), greffe + "_DCA_MAJ_*.zip"),
                .. RecoitFormalites(greffe) ? InpiFormalites.Attente(dossierReception, greffe) : [],
                .. RecoitActes(greffe) ? DematActes.Attente(dossierReception, greffe) : [],
                .. RecoitMandataires(greffe) ? DematMandataires.Attente(dossierReception, greffe) : [],
                .. RecoitDivergences(greffe) ? DivergencesBeneficiaires.Attente(dossierReception, greffe) : [],
                .. RecoitNotifications(greffe) ? NotificationsGreffes.Attente(dossierReception) : [],
                .. Lister(Path.Combine(dossierReception, SousDossierControle), greffe + "*.json")];
    }

    public async Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null) return [];
        var charges = new List<string>();
        if (FichiersEnAttente(greffe.Code).Count > 0) charges.Add(ChargeRecevoir);
        await using var cn = await commune.OuvrirAsync(ct);
        if (await FluxEntrants.FluxAIntegrerAsync(cn, DematComptesAnnuels.CodeEdi, greffe.Code, ct)
            || await FluxEntrants.FluxAIntegrerAsync(cn, DematComptesAnnuels.CodeMaj, greffe.Code, ct)
            || await FluxEntrants.FluxAIntegrerAsync(cn, DematControlePieces.CodeEdi, greffe.Code, ct)
            || (RecoitFormalites(greffe.Code) && await InpiFormalites.EnAttenteAsync(cn, greffe.Code, ct))
            || (RecoitNotifications(greffe.Code) && await NotificationsGreffes.EnAttenteAsync(cn, greffe.Code, ct))
            || (RecoitMandataires(greffe.Code) && await DematMandataires.EnAttenteAsync(cn, greffe.Code, ct))
            || (RecoitDivergences(greffe.Code) && await DivergencesBeneficiaires.EnAttenteAsync(cn, greffe.Code, ct))
            || (RecoitActes(greffe.Code) && await DematActes.EnAttenteAsync(cn, greffe.Code, ct))
            || charges.Count > 0)
            charges.Add(ChargeIntegrer);
        return charges;
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        try
        {
            await using var cn = await commune.OuvrirAsync(ct);
            var erreurs = new List<string>();
            if (element.Charge == ChargeRecevoir)
                erreurs.AddRange(await RecevoirAsync(cn, greffe, ct));
            else if (element.Charge == ChargeIntegrer)
            {
                await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
                var dca = await DematComptesAnnuels.IntegrerAsync(cn, baseGreffe, greffe, dossierPieces!, numeros, () => DateTime.Now, ct);
                if (RecoitFormalites(greffe))
                    erreurs.AddRange(await InpiFormalites.IntegrerAsync(cn, baseGreffe, greffe, dossierPieces!, numeros, ct));
                if (RecoitNotifications(greffe)) erreurs.AddRange(await NotificationsGreffes.IntegrerAsync(cn, baseGreffe, greffe, dossierPieces!, numeros, ct));
                if (RecoitActes(greffe)) erreurs.AddRange(await DematActes.IntegrerAsync(cn, baseGreffe, greffe, dossierPieces!, numeros, ct));
                if (RecoitMandataires(greffe)) erreurs.AddRange(await DematMandataires.IntegrerAsync(cn, baseGreffe, greffe, numeros, ct));
                if (RecoitDivergences(greffe)) erreurs.AddRange(await DivergencesBeneficiaires.IntegrerAsync(cn, baseGreffe, greffe, numeros, ct, declarations: declarations));
                var controles = await DematControlePieces.IntegrerAsync(cn, baseGreffe, greffe, () => DateTime.Now, ct);
                log.LogInformation("Dépôts dématérialisés, greffe {Greffe} : {Dca} comptes annuels et {Controles} contrôles de pièces intégrés",
                    greffe, dca.Traites, controles.Traites);
                erreurs.AddRange(dca.Erreurs);
                erreurs.AddRange(controles.Erreurs);
            }
            else throw new InvalidOperationException($"Charge inconnue pour {NomTraitement} : « {element.Charge} » (attendu « {ChargeRecevoir} » ou « {ChargeIntegrer} »).");

            // La V2 journalise et ecrit a l'administrateur de l'EDI (FluxEntrant._SetErreur) ; la V3 ecrit au journal technique.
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

    /// <summary>Prend les fichiers recus du greffe : chacun inscrit puis range (Traités / Rejetés). Rend les erreurs.</summary>
    public async Task<IReadOnlyList<string>> RecevoirAsync(Microsoft.Data.SqlClient.SqlConnection cn, string greffe, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var fichier in FichiersEnAttente(greffe))
        {
            ct.ThrowIfCancellationRequested();
            var dossier = Path.GetDirectoryName(fichier)!;
            BilanReceptionDemat bilan;
            if (Path.GetFileName(dossier) is InpiFormalites.Code or InpiFormalites.Maj)
                bilan = await InpiFormalites.RecevoirAsync(cn, greffe, Path.GetFileName(dossier), Path.GetFileName(fichier),
                    await File.ReadAllBytesAsync(fichier, ct), fichier, ct);
            else if (Path.GetFileName(dossier) is NotificationsGreffes.Reception or NotificationsReponses.Reception)
                bilan = await NotificationsGreffes.RecevoirAsync(cn, Path.GetFileName(dossier), Path.GetFileName(fichier), await File.ReadAllBytesAsync(fichier, ct), fichier, RecoitNotifications, ct);
            else if (Path.GetFileName(dossier) is DematActes.Code or DematActes.Maj)
                bilan = await DematActes.RecevoirAsync(cn, greffe, Path.GetFileName(dossier), Path.GetFileName(fichier), await File.ReadAllBytesAsync(fichier, ct), fichier, ct);
            else if (Path.GetFileName(dossier) == DematMandataires.Code)
                bilan = await DematMandataires.RecevoirAsync(cn, greffe, Path.GetFileName(fichier), await File.ReadAllBytesAsync(fichier, ct), fichier, ct);
            else if (Path.GetFileName(dossier) == DivergencesBeneficiaires.Code)
                bilan = await DivergencesBeneficiaires.RecevoirAsync(cn, greffe, Path.GetFileName(fichier), await File.ReadAllBytesAsync(fichier, ct), fichier, ct);
            else if (string.Equals(Path.GetFileName(dossier), SousDossierDca, StringComparison.OrdinalIgnoreCase))
                bilan = await DematComptesAnnuels.RecevoirAsync(cn, Path.GetFileName(fichier), await File.ReadAllBytesAsync(fichier, ct), fichier, DateTime.Now, ct);
            else if (Path.GetFileName(dossier) == DematComptesAnnuels.CodeMaj)
                bilan = await DematComptesAnnuels.RecevoirAsync(cn, Path.GetFileName(fichier), await File.ReadAllBytesAsync(fichier, ct), fichier, DateTime.Now, ct, DematComptesAnnuels.CodeMaj);
            else
            {
                // _CleanDirectoryReponses : la V2 ecarte d'abord ce qui n'est pas du JSON (ici, seuls les « *.json » sont listes).
                bilan = await DematControlePieces.RecevoirAsync(cn, fichier, dossier, DateTime.Now, ct);
            }
            if (bilan.Erreur is not null) erreurs.Add($"{bilan.Fichier} : {bilan.Erreur}");
            var rangement = Path.Combine(dossier, bilan.IdFichier is null ? DematControlePieces.DossierRejetes : DematControlePieces.DossierTraites);
            Directory.CreateDirectory(rangement);
            var destination = Path.Combine(rangement, Path.GetFileName(fichier));
            if (Path.GetFileName(dossier) is InpiFormalites.Code or InpiFormalites.Maj or DematActes.Code or DematActes.Maj or DematComptesAnnuels.CodeMaj)
            {
                if (File.Exists(destination)) destination += "." + Guid.NewGuid().ToString("N");
                File.Move(fichier, destination);
            }
            else File.Move(fichier, destination, overwrite: true);
        }
        return erreurs;
    }
}

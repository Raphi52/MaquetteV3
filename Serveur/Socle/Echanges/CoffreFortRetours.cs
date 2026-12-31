using System.Data;
using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES TROIS RETOURS DU COFFRE-FORT ELECTRONIQUE, sur les depots de CoffreFortDepots.cs. Lot 20 du plan-30d57fd7.
///   1. le compte rendu du fichier (FW_CTFIC : ExteliaCTEdiEntrant.cs puis CoffreFortEdiEntrantCT.cs) : pris (TC) ; rejete (RT) ;
///   2. l'avis d'envoi (CFEC_AVIS_ENVOI : CoffreFortEdiEntrantAVENV.cs), depot par depot : la plateforme l'a pris ou refuse ;
///   3. l'avis de reception (CFEC_AVIS_RECEPTION : CoffreFortEdiEntrantAVREC.cs) : le document est dans le coffre (etat 4), ou refuse (etat 9).
/// Le greffe renvoie un accuse de reception (FW_ARFIC) pour chaque fichier d'avis, jamais pour un compte rendu (EDI_ENTRANT.EDIENT_CODE_EDI_SORTANT_AR).
/// CE QUE LA V3 FAIT AUTREMENT : un rejet total qui ne nomme AUCUN depot rejette le fichier entier ; RIG v2 le renverrait sans fin.
/// NON ECRIT, comme dans RIG v2 : la date de lecture (CFEC_DATE_LECTURE), que seul l'ancien retour NT, abandonne, portait.
/// </summary>
public static class RetoursCoffreFort
{
    public const string CodeCompteRendu = "DEMAT_COFFRE_FORT_CT", CodeAvisEnvoi = "DEMAT_COFFRE_FORT_AV", CodeAvisReception = "DEMAT_COFFRE_FORT_RE";
    /// <summary>L'accuse que le greffe renvoie. Le portail n'accuse plus le fichier de depots : son ancien accuse porte le meme code, tache eteinte dans RIG v2.</summary>
    public const string CodeAccuse = "DEMAT_COFFRE_FORT_AR";
    public const string RejetTotal = "Ce dépôt fait partie d'un rejet total des dépôts envoyés.";
    private const int FichierRefuse = 7;

    private static readonly string[] Codes = [CodeCompteRendu, CodeAvisEnvoi, CodeAvisReception];

    // ================================================================================================= 1. RECEVOIR

    /// <summary>Le refus du fichier (null : pris, ou deja recu). Un avis fait un flux par depot.</summary>
    internal static async Task<string?> RecevoirAsync(SqlConnection commune, IReadOnlyDictionary<string, GreffeInfogreffe> greffes, string dossierSchemas, string nom, byte[] contenu, string? origine, DateTime le, CancellationToken ct)
    {
        var decode = MessagesExtelia.Decoder(nom);
        var (code, schema, avis) = decode is not { Plateforme: DepotsCoffreFort.Plateforme } ? default : decode.Type switch
        {
            "CTFIC" => (CodeCompteRendu, "fw_accuse_traitement_fichier.xsd", (string?)null),
            "AVENV" => (CodeAvisEnvoi, "cfec_avis_envoi.xsd", "avisEnvoi"),
            "AVREC" => (CodeAvisReception, "cfec_avis_reception.xsd", "avisReception"),
            _ => default,
        };
        if (code is null) return "ce nom n'est pas celui d'un retour du coffre-fort (types CTFIC, AVENV, AVREC de la plateforme CFEC attendus)";
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        if (await MessagesExtelia.DejaRecuAsync(commune, tx, code, contenu, ct) is not null) return null;
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, code, nom, "XML", contenu, EtatsFichierEntrant.Recu, le, origine, null, null, ct);
        string? erreur = null;
        await tx.SaveAsync("flux", ct);
        try
        {
            var greffe = MessagesExtelia.Greffe(decode!, greffes) ?? throw new InvalidDataException("Impossible de récupérer le code greffe dans le nom fichier entrant");
            if (MessagesExtelia.Valider(contenu, Path.Combine(dossierSchemas, "EdiCoffreFort", schema)) is { } invalide) throw new InvalidDataException("Erreur lors de la vérification du Xsd, " + invalide);
            var racine = MessagesExtelia.Lire(contenu).DocumentElement!;
            if (avis is null)
                await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, code, greffe, "XML", contenu, null, MessagesExtelia.Valeur(racine, "nomFichierRecu"), le, ct);
            else
                foreach (XmlNode un in racine.SelectNodes(avis)!)
                {
                    var (depot, reference) = await DepotAsync(commune, tx, greffe, Identifiant(un), ct) is { } d ? (d.Depot, d.Reference) : ((int?)null, "N° dépôt : " + Identifiant(un));
                    var seul = new XmlDocument { XmlResolver = null };
                    seul.AppendChild(seul.ImportNode(un, true));
                    await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, code, greffe, "XML", MessagesExtelia.Ecrire(seul), depot, reference, le, ct);
                }
        }
        catch (Exception e) when (e is InvalidDataException or XmlException)
        {
            await tx.RollbackAsync("flux", ct);
            erreur = e.Message;
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, le, null, null, ct);
        await tx.CommitAsync(ct);
        return erreur;
    }

    private static string Identifiant(XmlNode avis) => MessagesExtelia.Valeur(avis, "referenceDepotGreffe/identifiantDepot");

    /// <summary>Le depot envoye sous ce numero, par ce greffe.</summary>
    private static async Task<(int Flux, int Depot, string Reference)?> DepotAsync(SqlConnection commune, SqlTransaction? tx, string greffe, string numero, CancellationToken ct)
    {
        if (!int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        await using var cmd = DepotsCoffreFort.Commande(commune, tx, "SELECT Id, RigId, ISNULL(Reference, '') FROM edi.FluxSortant WHERE Id = @n AND CodeEdi = @c AND CodeGreffe = @g AND RigId IS NOT NULL",
            ("@n", n), ("@c", DepotsCoffreFort.CodeEnvoi), ("@g", greffe));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.GetInt32(1), r.GetString(2)) : null;
    }

    // ================================================================================================= 2. INTEGRER

    public static async Task<bool> FluxAIntegrerAsync(SqlConnection commune, string greffe, CancellationToken ct)
    {
        foreach (var code in Codes)
            if (await FluxEntrants.FluxAIntegrerAsync(commune, code, greffe, ct)) return true;
        return false;
    }

    public static async Task<BilanRpva> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, DistributeurNumeros numeros, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (integres, erreurs, aDire) = (0, 0, new List<string>());
        // L'avis d'envoi avant l'avis de reception : le portail les emet dans cet ordre.
        foreach (var code in Codes)
            foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, code, greffe, ct))
            {
                ct.ThrowIfCancellationRequested();
                var le = maintenant();
                string? erreur = null;
                await using (var txCommune = (SqlTransaction)await commune.BeginTransactionAsync(ct))
                await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
                {
                    var geste = MessagesExtelia.Geste(baseGreffe, tx, le, numeros);
                    var racine = MessagesExtelia.Lire(flux.Flux ?? []).DocumentElement!;
                    try
                    {
                        if (code == CodeCompteRendu) await CompteRenduAsync(commune, txCommune, geste, flux, racine, aDire, ct);
                        else await AvisAsync(commune, txCommune, geste, flux, racine, aDire, ct);
                    }
                    catch (Exception e) when (e is InvalidOperationException or InvalidDataException or FormatException)
                    {
                        erreur = e.Message;
                    }
                    // Le depot d'abord : une coupure entre les deux rejoue le retour, qui repose les memes dates et le meme etat.
                    if (erreur is null) await tx.CommitAsync(ct); else { await tx.RollbackAsync(ct); await txCommune.RollbackAsync(ct); }
                    if (erreur is null)
                    {
                        await FluxEntrants.FinirFluxAsync(commune, flux.Id, EtatsFluxEntrant.Integre, flux.RigId, flux.Reference, null, le, ct, txCommune);
                        await txCommune.CommitAsync(ct);
                    }
                }
                if (erreur is null) { integres++; continue; }
                await FluxEntrants.FinirFluxAsync(commune, flux.Id, EtatsFluxEntrant.ErreurIntegration, flux.RigId, flux.Reference, erreur, le, ct);
                erreurs++;
                aDire.Add($"Coffre-fort, greffe {greffe}, retour {flux.Id} : {erreur}");
            }
        return new BilanRpva(integres, erreurs, aDire);
    }

    private static async Task CompteRenduAsync(SqlConnection commune, SqlTransaction tx, GesteEnCours geste, FluxEntrantAIntegrer flux, XmlElement doc, List<string> aDire, CancellationToken ct)
    {
        var (nom, etat) = (MessagesExtelia.Valeur(doc, "nomFichierRecu"), MessagesExtelia.Valeur(doc, "etatTraitementFichier"));
        (int Id, bool Deja)? trouve = null;
        await using (var cmd = DepotsCoffreFort.Commande(commune, tx, "SELECT TOP (1) Id, CompteRenduLe FROM edi.FichierSortant WITH (UPDLOCK) WHERE Nom = @n AND CodeEdi = @c ORDER BY Id DESC", ("@n", nom), ("@c", DepotsCoffreFort.CodeEnvoi)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct)) trouve = (r.GetInt32(0), !r.IsDBNull(1));
        if (trouve is not { } f) throw new InvalidOperationException($"Impossible de trouver le fichier envoyé correspondant au fichier {nom}");
        if (f.Deja) throw new InvalidOperationException($"Le compte rendu du fichier {nom} a déjà été reçu");
        if (etat == "RP") throw new InvalidOperationException("L'état du fichier CT est 'rejet partiel' qui n'est pas accepté dans les Edi du coffre-fort.");
        if (etat is not ("TC" or "RT")) throw new InvalidOperationException($"L'état du traitement reçu « {etat} » est inconnu");
        var le = MessagesExtelia.Date(doc, "dateHeureFichierRecu") ?? throw new InvalidOperationException($"Le compte rendu du fichier {nom} n'a pas de date");

        // Les depots en erreur sont nommes par leur piece, ou par « emetteur-numero ».
        var depots = new List<(int Flux, int Depot, string Piece)>();
        await using (var cmd = DepotsCoffreFort.Commande(commune, tx, "SELECT s.Id, s.RigId, ISNULL((SELECT TOP (1) p.Nom FROM edi.PieceJointeSortant AS p WHERE p.IdFlux = s.Id), '') FROM edi.FluxSortant AS s WHERE s.IdFichier = @f AND s.RigId IS NOT NULL", ("@f", f.Id)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) depots.Add((r.GetInt32(0), r.GetInt32(1), r.GetString(2)));
        var (enErreur, duFichier) = (new Dictionary<int, string>(), new List<string>());
        foreach (XmlNode fichier in doc.SelectNodes("fichierEnErreur")!)
        {
            var piece = depots.FirstOrDefault(d => d.Piece == MessagesExtelia.Valeur(fichier, "nomFichier"));
            var nomme = false;
            foreach (XmlNode index in fichier.SelectNodes("indexEnErreur")!)
            {
                var morceaux = MessagesExtelia.Valeur(index, "valeurIndex").Split('-');
                var cible = piece.Flux != 0 ? piece.Flux : morceaux.Length == 2 && int.TryParse(morceaux[1], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && depots.Any(d => d.Flux == n) ? n : 0;
                if (cible == 0) continue;
                nomme = true;
                var motif = Motif(index);
                enErreur[cible] = enErreur.TryGetValue(cible, out var avant) ? avant + "\r\n" + motif : motif;
            }
            if (!nomme) duFichier.AddRange(fichier.SelectNodes("indexEnErreur")!.Cast<XmlNode>().Select(Motif));
        }
        if (etat == "RT" && enErreur.Count == 0 && duFichier.Count == 0) duFichier.Add("le portail n'a pas donné de motif");

        await DepotsCoffreFort.ExecuterAsync(commune, tx, """
            UPDATE edi.FichierSortant SET CompteRenduLe = @le, EtatCompteRendu = @e, IdFichierCompteRendu = (SELECT IdFichier FROM edi.FluxEntrant WHERE Id = @x), Erreur = ISNULL(@m, Erreur), Etat = CASE WHEN @m IS NULL THEN Etat ELSE @refuse END
            WHERE Id = @f
            """, ct, ("@le", le), ("@e", etat), ("@x", flux.Id), ("@m", duFichier.Count == 0 ? null : "Erreurs CT : " + string.Join("\r\n", duFichier)), ("@refuse", FichierRefuse), ("@f", f.Id));
        foreach (var (id, motif) in enErreur)
            await DepotsCoffreFort.ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Etat = @e, Erreur = @m WHERE Id = @id", ct, ("@e", EtatsFluxSortant.ErreurIntegration), ("@m", "Erreur CT : " + motif), ("@id", id));
        foreach (var d in depots)
            if (etat == "TC")
                await geste.EcrireAsync("UPDATE v2.DEMAT_CFEC SET CFEC_DATE_RECEPTION_AR = @le, CFEC_DATE_RECEPTION_CT = @le WHERE CFEC_ID_CFEC = @id", ct, Date("@le", le), new SqlParameter("@id", d.Depot));
            else if (duFichier.Count > 0 || enErreur.ContainsKey(d.Flux))
                await RejeterAsync(geste, d.Depot, RejetTotal, ct);
            else
                // Rejete avec les autres, sans faute a lui : il repart dans le fichier suivant.
                await DepotsCoffreFort.ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Etat = @e, IdFichier = NULL WHERE Id = @id AND Etat = @dans", ct, ("@e", EtatsFluxSortant.Extrait), ("@id", d.Flux), ("@dans", EtatsFluxSortant.DansFichier));
        if (etat == "RT") aDire.Add($"Coffre-fort : le portail a rejeté le fichier {nom} : {string.Join(" ; ", duFichier.Concat(enErreur.Select(e => $"dépôt {e.Key} : {e.Value}")))}");
    }

    private static string Motif(XmlNode index)
        => string.Join(" ; ", index.SelectNodes("erreur")!.Cast<XmlNode>().Select(e => $"{MessagesExtelia.Valeur(e, "codeErreur")} ({MessagesExtelia.Valeur(e, "libelleErreur")})"));

    private static async Task AvisAsync(SqlConnection commune, SqlTransaction tx, GesteEnCours geste, FluxEntrantAIntegrer flux, XmlElement avis, List<string> aDire, CancellationToken ct)
    {
        var (envoi, numero) = (flux.CodeEdi == CodeAvisEnvoi, Identifiant(avis));
        if (await DepotAsync(commune, tx, flux.CodeGreffe, numero, ct) is not { } d) throw new InvalidOperationException($"Impossible de lier le flux entrant à un flux sortant (dépôt {numero}).");
        var (accepte, rejet) = envoi ? (avis.SelectSingleNode("depotAccepteSes"), avis.SelectSingleNode("depotRejeteSes")) : (avis.SelectSingleNode("depotAccepteCecurity"), avis.SelectSingleNode("depotRejeteCecurity"));
        int touches;
        if (accepte is not null)
        {
            var le = MessagesExtelia.Date(accepte, envoi ? "dateHeureAvisEnvoi" : "dateHeureAvisReception") ?? throw new InvalidOperationException($"L'avis du dépôt {numero} n'a pas de date");
            touches = await geste.EcrireAsync(envoi ? "UPDATE v2.DEMAT_CFEC SET CFEC_DATE_RECEPTION_CT = @le WHERE CFEC_ID_CFEC = @id"
                : $"UPDATE v2.DEMAT_CFEC SET CFEC_DATE_DEPOT = @le, CFEC_DATE_ACCUSE_RECEPTION = @le, CFEC_ETAT = '{DepotsCoffreFort.Valide}' WHERE CFEC_ID_CFEC = @id", ct, Date("@le", le), new SqlParameter("@id", d.Depot));
        }
        else if (rejet is not null)
        {
            var motif = "Erreur : " + MessagesExtelia.Valeur(rejet, "libelleErreur") + string.Concat(rejet.SelectNodes("detailErreur")!.Cast<XmlNode>().Select(x => "\r\nDétail erreur : " + MessagesExtelia.Valeur(x, "libelleDetailErreur")));
            touches = await RejeterAsync(geste, d.Depot, motif, ct);
            await DepotsCoffreFort.ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Etat = @e, Erreur = @m WHERE Id = @id", ct, ("@e", EtatsFluxSortant.ErreurIntegration), ("@m", motif), ("@id", d.Flux));
            aDire.Add($"Coffre-fort, dépôt {d.Reference} : refusé par le {(envoi ? "portail" : "coffre")}. {motif}");
        }
        else throw new InvalidOperationException($"Problème, le dépôt n'a été ni accepté ni rejeté dans l'avis {(envoi ? "d'envoi" : "de réception")}.");
        if (touches == 0) throw new InvalidOperationException($"L'enregistrement d'id. {d.Depot} n'a pas pu être récupéré dans la table DEMAT_CFEC.");
        if (!envoi || rejet is not null)
            await DepotsCoffreFort.ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET IdFluxReponse = @f WHERE Id = @id", ct, ("@f", flux.Id), ("@id", d.Flux));
    }

    private static Task<int> RejeterAsync(GesteEnCours geste, int depot, string motif, CancellationToken ct)
        => geste.EcrireAsync($"UPDATE v2.DEMAT_CFEC SET CFEC_ETAT = '{DepotsCoffreFort.Rejete}', CFEC_ERREUR = @m WHERE CFEC_ID_CFEC = @id", ct, new SqlParameter("@m", motif), new SqlParameter("@id", depot));

    private static SqlParameter Date(string nom, DateTime le) => new(nom, SqlDbType.DateTime) { Value = le };
}

/// <summary>
/// LE COFFRE-FORT AU FIL DE LA JOURNEE : les editions cochees deviennent des depots, les depots un fichier, les retours leur etat. ETEINT PAR DEFAUT (« Echanges:CoffreFort:Greffes » vide).
/// A remplir pour l'allumer, depuis la base EDI de RIG v2 : Greffes, DossierReception, DossierSchemas (celui qui contient EdiCoffreFort\cfec_*.xsd), Destinataire (la plateforme), IdfCft, et par
/// greffe « 3801:CodeClient », « 3801:CodeAbonne », « 3801:CodeGreffeExtelia ». Le fichier est pose dans le dossier de sortie, jamais envoye d'ici.
/// </summary>
public sealed class EchangeCoffreFort(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration,
                                      ILogger<EchangeCoffreFort> log) : EchangeJudiciaire(catalogue, commune, numeros, journal, supervision, configuration, log)
{
    public const string NomTraitement = "echanges-coffre-fort";

    public override string Nom => NomTraitement;
    protected override string Section => "CoffreFort";

    protected override IReadOnlyDictionary<string, TypeFichierInfogreffe> Accuses
        => new[] { RetoursCoffreFort.CodeAvisEnvoi, RetoursCoffreFort.CodeAvisReception }.ToDictionary(c => c, _ => new TypeFichierInfogreffe(RetoursCoffreFort.CodeAccuse, "ARFIC", DepotsCoffreFort.Plateforme, "ARFICCFEC", Exige("Destinataire")));

    protected override bool EstDuGreffe(string nomFichier, string greffe)
        => MessagesExtelia.Decoder(nomFichier) is not { } n || (MessagesExtelia.Greffe(n, CodesGreffes()) is not { } g || string.Equals(g, greffe, StringComparison.OrdinalIgnoreCase));

    protected override Task<bool> AIntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => RetoursCoffreFort.FluxAIntegrerAsync(commune, greffe, ct);
    protected override Task<bool> APreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => DepotsCoffreFort.DusAsync(commune, baseGreffe, greffe, ct);

    protected override Task<string?> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] contenu, string chemin, CancellationToken ct)
        => RetoursCoffreFort.RecevoirAsync(commune, CodesGreffes(), Exige("DossierSchemas"), nom, contenu, chemin, DateTime.Now, ct);

    protected override async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var bilan = await RetoursCoffreFort.IntegrerAsync(commune, baseGreffe, greffe, Numeros, () => DateTime.Now, ct);
        if (bilan.Integres > 0) Log.LogInformation("Coffre-fort, greffe {Greffe} : {Integres} retours intégrés", greffe, bilan.Integres);
        return bilan.ADire;
    }

    protected override async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var codes = CodesGreffes().GetValueOrDefault(greffe) ?? throw new InvalidOperationException($"Coffre-fort : les codes du greffe {greffe} ne sont pas réglés (Echanges:CoffreFort:{greffe}:CodeClient, CodeAbonne)");
        var (crees, relances, aDire) = await DepotsCoffreFort.CreerAsync(baseGreffe, greffe, Numeros, () => DateTime.Now, ct);
        if (crees + relances > 0) Log.LogInformation("Coffre-fort, greffe {Greffe} : {Crees} dépôts créés, {Relances} remis à envoyer", greffe, crees, relances);
        var fichiers = await DepotsCoffreFort.EnvoyerAsync(commune, Commune.OuvrirAsync, baseGreffe, greffe, codes, Exige("Destinataire"), Exige("DossierSchemas"), Reglage("IdfCft"), Numeros, DossierSortie, () => DateTime.Now, ct);
        foreach (var f in fichiers.Where(f => f.Chemin is not null)) Log.LogInformation("Coffre-fort : {Nom} construit ({Depots} dépôts), posé dans {Chemin}, non envoyé", f.Nom, f.Saisines.Count, f.Chemin);
        return [.. aDire, .. fichiers.Where(f => f.Erreur is not null).Select(f => f.Erreur!)];
    }
}

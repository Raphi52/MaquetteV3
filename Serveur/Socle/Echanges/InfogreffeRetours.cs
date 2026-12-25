using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES RETOURS D'INFOGREFFE, 3e et 4e etapes d'InfogreffeTransmissions.cs : ce que le centre dit d'un fichier envoye (accuse, compte rendu), ce qu'il dit de chaque piece
/// ou de chaque Kbis (reponse), et l'accuse que le greffe lui renvoie. RIG v2 : ExteliaAREdiEntrant, ExteliaCTEdiEntrant, GEIDEDeCIxCTEdiEntrant,
/// GEIDEDeCIxRECENEdiEntrant et ses trois integrations, EdiKbisXmlEdiEntrantCI, ExteliaAREdiSortant.
/// </summary>
public static partial class TransmissionsInfogreffe
{
    /// <summary>L'EDI d'un fichier de retour, lu dans son nom ; null pour une commande ou un nom inconnu.</summary>
    public static string? CodeRetour(string nom)
        => Regex.Match(nom, @"T([A-Z]{5})(?:S\d{3})?P([A-Z0-9]{3,4})\.xml$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } m
           && Retours.TryGetValue((m.Groups[1].Value.ToUpperInvariant(), m.Groups[2].Value.ToUpperInvariant()), out var code) ? code : null;

    /// <summary>Le refus d'un fichier : il est inscrit en erreur, avec ce texte, et ne change rien d'autre.</summary>
    private sealed class RetourRefuse(string message) : Exception(message);

    /// <summary>
    /// Recoit un fichier de retour du greffe : inscrit, lu, et applique a ce qu'il concerne, d'un seul tenant dans les deux bases. Le meme contenu recu une seconde fois
    /// ne change rien. Un fichier refuse est inscrit en erreur avec son motif.
    /// </summary>
    public static async Task<BilanRetourInfogreffe> RecevoirAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, GreffeInfogreffe codes, string nom, byte[] contenu, string? origine,
                                                                  string schemas, DateTime le, CancellationToken ct)
    {
        if (CodeRetour(nom) is not { } edi) return new BilanRetourInfogreffe(nom, null, null, 0, false, true, [$"Le fichier {nom} n'est pas un retour d'Infogreffe connu."]);
        var avertissements = new List<string>();
        try
        {
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            await using (var verrou = new SqlCommand("""
                DECLARE @r int; EXEC @r = sp_getapplock @Resource = N'edi.RetoursInfogreffe', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 60000;
                IF @r < 0 THROW 50000, 'Une autre réception des retours d''Infogreffe est en cours.', 1;
                """, commune, tx)) await verrou.ExecuteNonQueryAsync(ct);
            await using (var deja = Commande(commune, tx, "SELECT TOP (1) Id FROM edi.FichierEntrant WHERE CodeEdi = @edi AND Nom = @nom AND Etat = @traite AND Contenu = @c ORDER BY Id;",
                [("@edi", edi), ("@nom", nom), ("@traite", EtatsFichierEntrant.Traite), ("@c", contenu)]))
                if (await deja.ExecuteScalarAsync(ct) is int id) return new BilanRetourInfogreffe(nom, edi, id, 0, true, false, []);
            await using var txGreffe = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
            var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, edi, nom, "XML", contenu, EtatsFichierEntrant.Recu, le, origine, IdfCft, null, ct);
            XElement document;
            try { document = Lire(contenu); }
            catch (XmlException e) { throw new RetourRefuse($"Impossible de charger le xml {nom} : {e.Message}"); }
            if (Valider(contenu, schemas, SchemaRetour(edi)) is { } invalide) throw new RetourRefuse($"Erreur de validation du fichier xml {nom} : {invalide}");
            var r = new Retour(commune, tx, baseGreffe, txGreffe, greffe, codes, edi, nom, fichier, le, document, avertissements);
            var flux = document.Name.LocalName switch
            {
                "FW_ARFIC" => await AccuseAsync(r, ct),
                "FW_CTFIC" => await CompteRenduAsync(r, ct),
                "GEID_REPONSE_CENTRALISATION" => await ReponsesPiecesAsync(r, ct),
                "CDGF_REPONSE_CENTRALISATION_DONNEES_GREFFES" => await ReponsesKbisAsync(r, ct),
                var racine => throw new RetourRefuse($"La racine « {racine} » du fichier {nom} n'est pas connue"),
            };
            await FluxEntrants.FinirFichierAsync(commune, tx, fichier, EtatsFichierEntrant.Traite, null, le, null, null, ct);
            // Le greffe d'abord : si la base commune tombe entre les deux, le fichier reste a recevoir et remet les memes valeurs.
            await txGreffe.CommitAsync(ct);
            await tx.CommitAsync(ct);
            return new BilanRetourInfogreffe(nom, edi, fichier, flux, false, false, avertissements);
        }
        catch (Exception e) when (e is RetourRefuse or FormatException)
        {
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, edi, nom, "XML", contenu, EtatsFichierEntrant.Recu, le, origine, IdfCft, null, ct);
            await FluxEntrants.FinirFichierAsync(commune, tx, fichier, EtatsFichierEntrant.ErreurTraitement, e.Message, le, null, null, ct);
            await tx.CommitAsync(ct);
            return new BilanRetourInfogreffe(nom, edi, fichier, 0, false, true, [e.Message]);
        }
    }

    private sealed record Retour(SqlConnection Commune, SqlTransaction Tx, SqlConnection BaseGreffe, SqlTransaction TxGreffe, string Greffe, GreffeInfogreffe Codes, string CodeEdi, string Nom, int IdFichier,
                                 DateTime Le, XElement Document, List<string> Avertissements)
    {
        public Task<int> CommunAsync(string sql, CancellationToken ct, params (string, object?)[] p) => ExecuterAsync(Commune, Tx, sql, ct, p);
        public Task<int> GreffeAsync(string sql, CancellationToken ct, params (string, object?)[] p) => ExecuterAsync(BaseGreffe, TxGreffe, sql, ct, p);
    }

    /// <summary>EXTELIA_FICHIER_TYPE.EXFITY_XML_SCHEMA_VALIDATEUR et EDIENT_PARAMETRE SchemaValidateur, par EDI.</summary>
    private static string SchemaRetour(string edi) => edi switch
    {
        "DEMAT_GEIDE_RC" => Path.Combine("EdiGEIDEDeCIxRCS", "geid_reponse_centralisation.xsd"),
        "KBISXML_CI" => Path.Combine("KBisXml", "EDI", "cdgf_reponse_centralisation_donnees_greffes.xsd"),
        _ => edi.EndsWith("_CT", StringComparison.Ordinal) ? Path.Combine("EdiCoffreFort", "fw_accuse_traitement_fichier.xsd") : SchemaAccuse,
    };

    private const string SchemaAccuse = "fw_accuse_reception_fichier.xsd";

    private static string Texte(XElement? e, string nom) => e?.Element(nom)?.Value ?? "";

    /// <summary>Un flux envoye par ce greffe, par son numero.</summary>
    private static async Task<(string Edi, int? RigId)?> FluxEnvoyeAsync(Retour r, string numero, CancellationToken ct)
    {
        if (!int.TryParse(numero, NumberStyles.None, C, out var id)) return null;
        await using var cmd = Commande(r.Commune, r.Tx, "SELECT CodeEdi, RigId FROM edi.FluxSortant WHERE Id = @id AND CodeGreffe = @g;", [("@id", id), ("@g", r.Greffe)]);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        return await l.ReadAsync(ct) ? (l.GetString(0), l.IsDBNull(1) ? null : l.GetInt32(1)) : null;
    }

    /// <summary>Le fichier envoye que nomme un accuse ou un compte rendu ; son nom porte les codes du greffe.</summary>
    private static async Task<(int Id, string Edi, DateTime? Accuse, DateTime? CompteRendu)> FichierEnvoyeAsync(Retour r, CancellationToken ct)
    {
        var recu = Texte(r.Document, "nomFichierRecu");
        await using var cmd = Commande(r.Commune, r.Tx, "SELECT TOP (1) Id, CodeEdi, AccuseRecuLe, CompteRenduLe FROM edi.FichierSortant WHERE Nom = @nom AND Etat <> @refuse ORDER BY Id DESC;",
            [("@nom", recu), ("@refuse", EtatsFichierSortant.ErreurConstruction)]);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        if (!recu.StartsWith($"C{r.Codes.CodeClient}A{r.Codes.CodeAbonne}", StringComparison.Ordinal) || !await l.ReadAsync(ct))
            throw new RetourRefuse($"Impossible de trouver le fichier envoyé correspondant au fichier {recu}");
        return (l.GetInt32(0), l.GetString(1), l.IsDBNull(2) ? null : l.GetDateTime(2), l.IsDBNull(3) ? null : l.GetDateTime(3));
    }

    private static DateTime DateRecue(Retour r) => DateTime.Parse(Texte(r.Document, "dateHeureFichierRecu"), C);

    // ------------------------------------------------------------------------------------------------ l'accuse et le compte rendu d'un fichier

    /// <summary>ExteliaAREdiEntrant.TraiterFichier, puis GEIDEDeCIxRCSAREdiEntrant : les actes du fichier passent « recu » s'ils n'ont pas deja mieux, ni ete remis a envoyer.</summary>
    private static async Task<int> AccuseAsync(Retour r, CancellationToken ct)
    {
        var f = await FichierEnvoyeAsync(r, ct);
        if (f.Accuse is { } deja) throw new RetourRefuse($"On a déjà accusé réception à la date du {deja.ToString("dd/MM/yyyy HH:mm:ss", C)} du fichier {Texte(r.Document, "nomFichierRecu")}");
        await r.CommunAsync("UPDATE edi.FichierSortant SET IdFichierAccuse = @e, AccuseRecuLe = @le WHERE Id = @id;", ct, ("@e", r.IdFichier), ("@le", DateRecue(r)), ("@id", f.Id));
        if (f.Edi == CodeRcs)
            await r.GreffeAsync($"UPDATE rcs.ActeDepose SET EtatInfogreffe = '{EtatsGeide.Recu}' WHERE Id IN ({Liste}) AND ISNULL(EtatInfogreffe, '') NOT IN ('1', '4', '9', '10', '11');", ct,
                ("@ids", await LignesDuFichierAsync(r, f.Id, [], ct)));
        return 0;
    }

    private const string Liste = "SELECT CONVERT(int, value) FROM STRING_SPLIT(@ids, ',') WHERE value <> ''";

    /// <summary>Les lignes du greffe des flux d'un fichier, sauf celles de ces flux.</summary>
    private static async Task<string> LignesDuFichierAsync(Retour r, int idFichier, IReadOnlyCollection<int> sauf, CancellationToken ct)
    {
        await using var cmd = Commande(r.Commune, r.Tx, "SELECT Id, RigId FROM edi.FluxSortant WHERE IdFichier = @id AND RigId IS NOT NULL;", [("@id", idFichier)]);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        var ids = new List<int>();
        while (await l.ReadAsync(ct)) if (!sauf.Contains(l.GetInt32(0))) ids.Add(l.GetInt32(1));
        return string.Join(',', ids);
    }

    /// <summary>
    /// ExteliaCTEdiEntrant / GEIDEDeCIxCTEdiEntrant : le fichier est traite (TC), rejete en partie (RP) ou en entier (RT). Les pieces en erreur gardent leur motif, les
    /// autres sont validees. Un acte deja repondu, ou remis « a envoyer » par le greffe, n'est pas retouche.
    /// </summary>
    private static async Task<int> CompteRenduAsync(Retour r, CancellationToken ct)
    {
        var etat = Texte(r.Document, "etatTraitementFichier");
        if (etat is not ("TC" or "RP" or "RT")) throw new RetourRefuse($"L'état du traitement reçu {etat} est inconnu (valeurs attendues : TC, RP, RT)");
        var f = await FichierEnvoyeAsync(r, ct);
        if (f.CompteRendu is { } deja) throw new RetourRefuse($"Le compte rendu du fichier {Texte(r.Document, "nomFichierRecu")} a déjà été reçu, daté du {deja.ToString("dd/MM/yyyy HH:mm:ss", C)}");
        var date = DateRecue(r);
        await r.CommunAsync("UPDATE edi.FichierSortant SET IdFichierCompteRendu = @e, CompteRenduLe = @le, EtatCompteRendu = @etat WHERE Id = @id;", ct,
            ("@e", r.IdFichier), ("@le", date), ("@etat", etat), ("@id", f.Id));

        // Les erreurs, par numero de flux (« 00070031-181805102 » : l'emetteur, puis le numero) ; celles qui n'en nomment pas concernent le fichier.
        var erreurs = new Dictionary<int, string>();
        var duFichier = new List<string>();
        if (etat != "TC")
            foreach (var index in r.Document.Elements("fichierEnErreur").Elements("indexEnErreur"))
            {
                var valeur = Texte(index, "valeurIndex");
                var texte = f.Edi == CodeRcs
                    ? string.Join("\r\n", index.Elements("erreur").Select((e, i) => $"Erreur CT n°{(i + 1).ToString(C)} : {Texte(e, "rubriqueEnErreur")} ({Texte(e, "valeurEnErreur")}) - {Texte(e, "codeErreur")} ({Texte(e, "libelleErreur")})"))
                    : string.Concat(index.Elements("erreur").Select(e => Texte(e, "libelleErreur")));
                if (valeur.Length > 9 && int.TryParse(valeur.AsSpan(9), NumberStyles.None, C, out var flux)) erreurs[flux] = erreurs.TryGetValue(flux, out var avant) ? avant + "\r\n" + texte : texte;
                else duFichier.Add(texte);
            }
        if (duFichier.Count > 0)
            await r.CommunAsync("UPDATE edi.FichierSortant SET Etat = @e, Erreur = @m WHERE Id = @id;", ct, ("@e", EtatFichierRefuse), ("@m", string.Join("\r\n", duFichier)), ("@id", f.Id));
        if (etat != "TC")
            r.Avertissements.Add($"Le fichier {Texte(r.Document, "nomFichierRecu")} a reçu un rejet {(etat == "RP" ? "partiel" : "total")} : "
                + string.Join(" ; ", erreurs.Select(e => $"flux {e.Key.ToString(C)} : {e.Value}").Concat(duFichier)));

        var judiciaire = Judiciaire(f.Edi);
        foreach (var (flux, texte) in erreurs)
        {
            if (await FluxEnvoyeAsync(r, flux.ToString(C), ct) is not { } envoye) { r.Avertissements.Add($"Le flux {flux.ToString(C)}, en erreur dans {r.Nom}, est introuvable"); continue; }
            await r.CommunAsync("UPDATE edi.FluxSortant SET Etat = @e, Erreur = @m WHERE Id = @id;", ct, ("@id", flux), ("@m", judiciaire is null ? texte : "Erreur CT : " + texte),
                ("@e", judiciaire is null ? EtatsFluxSortant.ErreurIntegration : EtatsFluxSortant.ErreurExtraction));
            if (f.Edi == CodeRcs)
                await r.GreffeAsync($"""
                    UPDATE rcs.ActeDepose SET EtatInfogreffe = '{EtatsGeide.RejeteCompteRendu}', MotifRejetInfogreffe = @m, CompteRenduInfogreffeLe = @le
                    WHERE Id = @id AND ISNULL(EtatInfogreffe, '') NOT IN ('1', '4', '9');
                    """, ct, ("@m", FluxEntrants.Couper(texte, LongueurMotif)), ("@le", date), ("@id", envoye.RigId));
            else if (judiciaire is { } t && await r.GreffeAsync($"""
                         UPDATE {t.Table} SET {t.Prefixe}_ETAT_DEMAT_GEID = '9', {t.Prefixe}_MOTIF_REJET_DEMAT_CT = @m, {t.Prefixe}_DATE_RECEPTION_DEMAT_CT = @le WHERE {t.Cle} = @id;
                         """, ct, ("@m", texte), ("@le", r.Le), ("@id", envoye.RigId)) == 0)
                await r.CommunAsync("UPDATE edi.FluxSortant SET Etat = @e, Erreur = @m WHERE Id = @id;", ct, ("@e", EtatFluxAnnule), ("@id", flux),
                    ("@m", $"Erreur CT : impossible de trouver la pièce {envoye.RigId?.ToString(C)} ressortie en erreur ({texte})"));
        }
        var valides = await LignesDuFichierAsync(r, f.Id, erreurs.Keys, ct);
        if (f.Edi == CodeRcs)
            await r.GreffeAsync($"UPDATE rcs.ActeDepose SET EtatInfogreffe = '{EtatsGeide.ValideCompteRendu}', CompteRenduInfogreffeLe = @le WHERE Id IN ({Liste}) AND ISNULL(EtatInfogreffe, '') NOT IN ('1', '4', '9');", ct,
                ("@ids", valides), ("@le", date));
        else if (judiciaire is { } t)
            await r.GreffeAsync($"UPDATE {t.Table} SET {t.Prefixe}_ETAT_DEMAT_GEID = '4', {t.Prefixe}_DATE_RECEPTION_DEMAT_CT = @le WHERE {t.Cle} IN ({Liste});", ct, ("@ids", valides), ("@le", r.Le));
        return 0;
    }

    /// <summary>FichierSortantEtat.EnvoiErreur.</summary>
    private const int EtatFichierRefuse = 7;

    /// <summary>La colonne ACTDP_EDI_INFOGREFFE_Motif_Rejet_GEIDE tient 400 caracteres.</summary>
    private const int LongueurMotif = 400;

    /// <summary>Les pieces et les decisions gardent leur etat dans deux tables aux colonnes jumelles.</summary>
    private static (string Table, string Prefixe, string Cle)? Judiciaire(string edi) => edi switch
    {
        CodeJudiciaire => ("v2.VIDIGED_INDEX", "VGIDX", "VGIDX_ID_VGIDX"), CodeDecision => ("v2.DEMAT_GEIDE_DDE_EDITION", "GEIDEDE", "GEIDEDE_ID_GEIDEDE"), _ => null,
    };

    // ------------------------------------------------------------------------------------------------ les reponses piece par piece

    /// <summary>GEIDEDeCIxRECENEdiEntrant.TraiterFichier puis IntegrerRig : un flux par reponse. Une reponse a un envoi inconnu refuse le fichier entier.</summary>
    private static async Task<int> ReponsesPiecesAsync(Retour r, CancellationToken ct)
    {
        if (Texte(r.Document, "destinataire") is var d && d != r.Codes.CodeClient + r.Codes.CodeAbonne) throw new RetourRefuse($"Le greffe est différent dans le nom du fichier {r.Nom} et dans son contenu ({d})");
        var flux = 0;
        foreach (var reponse in r.Document.Elements("reponseCentralisation"))
        {
            var numero = Texte(reponse.Element("referenceCentralisation"), NoeudNumero);
            if (await FluxEnvoyeAsync(r, numero, ct) is not { RigId: { } ligne } envoye) throw new RetourRefuse($"Erreur lors de la création des flux entrants : impossible de récupérer le flux envoyé {numero}");
            var (etat, idEnvoye) = (reponse.Element("etatCentralisation"), int.Parse(numero, C));
            var (code, motif) = (Texte(etat, "codeEtatCentralisation"), Texte(etat, "libelleComplementaireEtatCentralisation"));
            var id = await FluxEntrants.AjouterFluxAsync(r.Commune, r.Tx, r.IdFichier, envoye.Edi + "_RC", r.Greffe, "XML", Octets(reponse), ligne, code, r.Le, ct);
            var (reference, erreur) = envoye.Edi == CodeRcs ? await RepondreActeAsync(r, ligne, code, motif, ct) : await RepondrePieceAsync(r, envoye.Edi, idEnvoye, ligne, code, motif, ct);
            await FinirAsync(r, id, idEnvoye, reference, erreur, integre: erreur is null || envoye.Edi != CodeRcs, ct);
            if (erreur is not null) r.Avertissements.Add(erreur);
            else if (code == "KO") r.Avertissements.Add($"Infogreffe a refusé la pièce {ligne.ToString(C)} ({envoye.Edi}) : {motif}");
            flux++;
        }
        return flux;
    }

    private static async Task FinirAsync(Retour r, int flux, int? envoye, string reference, string? erreur, bool integre, CancellationToken ct)
    {
        await r.CommunAsync("UPDATE edi.FluxEntrant SET Etat = @e, Reference = @ref, Erreur = @err, IntegreLe = @le WHERE Id = @id;", ct, ("@id", flux), ("@le", r.Le), ("@err", erreur),
            ("@e", integre ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration), ("@ref", FluxEntrants.Couper(reference, FluxEntrants.LongueurReference)));
        if (envoye is not null) await r.CommunAsync("UPDATE edi.FluxSortant SET IdFluxReponse = @r WHERE Id = @id;", ct, ("@r", flux), ("@id", envoye));
    }

    /// <summary>GEIDEDeCIxRCSRECENEdiEntrant.IntegrerRig : l'acte est valide ou rejete ; remis « a envoyer » entre-temps, il garde cet etat.</summary>
    private static async Task<(string Reference, string? Erreur)> RepondreActeAsync(Retour r, int acte, string code, string motif, CancellationToken ct)
    {
        var touches = await r.GreffeAsync($"""
            UPDATE rcs.ActeDepose SET CompteRenduInfogreffeLe = @le,
                MotifRejetInfogreffe = CASE WHEN ISNULL(EtatInfogreffe, '') <> '1' AND @code = 'KO' THEN @motif ELSE MotifRejetInfogreffe END,
                EtatInfogreffe = CASE WHEN EtatInfogreffe = '1' THEN '1' WHEN @code = 'OK' THEN '{EtatsGeide.Valide}' WHEN @code = 'KO' THEN '{EtatsGeide.Rejete}' ELSE EtatInfogreffe END
            WHERE Id = @id;
            """, ct, ("@le", r.Le), ("@code", code), ("@motif", FluxEntrants.Couper(motif, LongueurMotif)), ("@id", acte));
        return (code + (motif.Length > 0 ? $" ({motif})" : ""), touches == 0 ? $"Impossible de trouver l'acte déposé d'id. {acte.ToString(C)} sur le greffe {r.Greffe}"
            : code is "OK" or "KO" ? null : $"L'état de centralisation {code} de l'acte déposé d'id. {acte.ToString(C)} est inconnu sur le greffe {r.Greffe} (valeur attendue : OK ou KO)");
    }

    /// <summary>GEIDEDeCIxJudVIRECENEdiEntrant et GEIDEDeCIxJudDERECENEdiEntrant : tout ce qui n'est pas « OK » est un rejet, et le flux envoye passe en erreur. Une
    /// piece supprimee depuis n'est pas une erreur de reception.</summary>
    private static async Task<(string Reference, string? Erreur)> RepondrePieceAsync(Retour r, string edi, int envoye, int ligne, string code, string motif, CancellationToken ct)
    {
        if (Judiciaire(edi) is not { } t) return (code, $"L'envoi {envoye.ToString(C)} ({edi}) n'attend pas ce type de réponse");
        var accepte = code == "OK";
        var touches = await r.GreffeAsync($"""
            UPDATE {t.Table} SET {t.Prefixe}_ETAT_DEMAT_GEID_RECEN = @e, {t.Prefixe}_MOTIF_REJET_DEMAT_RECEN = @m, {t.Prefixe}_DATE_RECEPTION_DEMAT_RECEN = @le WHERE {t.Cle} = @id;
            """, ct, ("@e", accepte ? EtatsGeide.Valide : EtatsGeide.Rejete), ("@m", accepte ? null : motif), ("@le", r.Le), ("@id", ligne));
        var reference = touches > 0 ? code : $"{(accepte ? "RC OK : " : "Erreur RC : ")}Impossible de trouver la pièce {ligne.ToString(C)}, supprimée depuis son envoi.";
        if (!accepte || touches == 0)
            await r.CommunAsync("UPDATE edi.FluxSortant SET Etat = @e, Erreur = @m WHERE Id = @id;", ct, ("@e", accepte ? EtatFluxAnnule : EtatsFluxSortant.ErreurIntegration),
                ("@m", touches > 0 ? "Erreur RC : " + motif : reference), ("@id", envoye));
        return accepte ? (reference, null) : (code, touches > 0 ? null : reference);
    }

    // ------------------------------------------------------------------------------------------------ les reponses aux Kbis

    private static readonly (string Recu, string Affiche)[] TypesControle =
        [("NON_BLOQ", "Avertissement"), ("BLOQ", "Bloquant"), ("CHRONO", "Avertissement"), ("INFO", "Information"), ("RADIE", "Information historique")];

    /// <summary>
    /// EdiKbisXmlEdiEntrantCI.TraiterFichier puis IntegrerRig : une reponse par Kbis envoye. Les controles d'Infogreffe sont ecrits sur l'extrait, avec leur gravite
    /// (B bloquante, A avertissement, I information, H historique) ; sans controle, l'extrait n'a plus d'erreur.
    /// </summary>
    private static async Task<int> ReponsesKbisAsync(Retour r, CancellationToken ct)
    {
        var flux = 0;
        foreach (var reponse in r.Document.Elements("centralisationParGreffe").Take(1).Elements("centralisationParReference"))
        {
            var numero = Texte(reponse.Element("referenceCentralisation"), NoeudNumero);
            var code = Texte(reponse.Element("etatCentralisation"), "codeEtatCentralisation");
            var envoye = await FluxEnvoyeAsync(r, numero, ct);
            var id = await FluxEntrants.AjouterFluxAsync(r.Commune, r.Tx, r.IdFichier, r.CodeEdi, r.Greffe, "XML", [.. "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n"u8, .. Octets(reponse)],
                envoye?.RigId, null, r.Le, ct);
            flux++;
            if (envoye is not { } e)
            {
                var inconnu = $"Erreur de récupération du flux sortant d'id {numero} sur le greffe {r.Greffe}";
                await FinirAsync(r, id, null, "impossible de trouver le flux sortant d'id " + numero, inconnu, integre: false, ct);
                r.Avertissements.Add(inconnu);
                continue;
            }
            var controles = reponse.Elements("controleFonctionnel").ToList();
            var nonInscrit = e.Edi == CodeNonInscrits;
            string? erreur = null;
            if (nonInscrit) { if (code == "KO") erreur = $"Le KBIS_XML_NI d'id {numero} sur le greffe {r.Greffe} est en erreur de centralisation"; }
            else
            {
                var types = controles.Select(c => Texte(c, "typeErreur").ToUpperInvariant()).ToList();
                var (avertissement, information) = (types.Any(t => t is "CHRONO" or "NON_BLOQ"), types.Contains("INFO"));
                var gravite = controles.Count == 0 ? null : types.Contains("BLOQ") ? "B" : avertissement && !information ? "A" : !avertissement && information ? "I" : types.Contains("RADIE") ? "H" : "A";
                var texte = controles.Count == 0 ? null : string.Join("\r\n", controles.Select((c, i) => (controles.Count > 1 ? $"{(i + 1).ToString(C)}. " : "") + ControlesKbis.Libelle(Texte(c, "codeErreur")) + "\r\n("
                    + TypesControle.Aggregate(Texte(c, "typeErreur") + " : ", (t, m) => t.Replace(m.Recu, m.Affiche, StringComparison.Ordinal)) + Texte(c, "libelleComplementaireErreur") + ")"));
                if (await r.GreffeAsync("UPDATE v2.KBIS_XML SET KBIS_LIBELLE_ERREUR = @t, KBIS_CATEGORIE_ERREUR = @g, KBIS_DATE_RETOUR = @le WHERE KBIS_ID_KBIS = @id;", ct,
                        ("@t", texte), ("@g", gravite), ("@le", r.Le), ("@id", e.RigId)) == 0)
                    erreur = $"Erreur de récupération du KBis XML d'id {e.RigId?.ToString(C)} sur le greffe {r.Greffe}";
                if (gravite == "B") r.Avertissements.Add($"Infogreffe refuse l'extrait Kbis {e.RigId?.ToString(C)} : {texte}");
            }
            var codes = string.Join(", ", controles.Select(c => Texte(c, "codeErreur")));
            await FinirAsync(r, id, int.Parse(numero, C), (nonInscrit ? "KBIS_XML_NI " : "") + code + (codes.Length > 0 ? $" ({codes})" : ""), erreur, integre: erreur is null || nonInscrit, ct);
            if (erreur is not null) r.Avertissements.Add(erreur);
        }
        return flux;
    }

    // ================================================================================================= 4. ACCUSER

    /// <summary>EdiSortant.FichierAConstruireAR : les fichiers recus de ce greffe que personne n'a encore accuses.</summary>
    public static async Task<IReadOnlyList<(int Id, string Edi, string Nom, DateTime Recu)>> SansAccuseAsync(SqlConnection commune, GreffeInfogreffe codes, CancellationToken ct,
                                                                                                             IReadOnlyDictionary<string, TypeFichierInfogreffe>? types = null)
    {
        await using var cmd = Commande(commune, null, """
            SELECT Id, CodeEdi, Nom, CreeLe FROM edi.FichierEntrant
            WHERE CodeEdi IN (SELECT value FROM STRING_SPLIT(@edis, ',')) AND IdAccuseEnvoye IS NULL AND Nom LIKE @debut ORDER BY CreeLe, Id;
            """, [("@edis", string.Join(',', (types ?? Accuses).Keys)), ("@debut", $"C{codes.CodeClient}A{codes.CodeAbonne}L%")]);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lus = new List<(int, string, string, DateTime)>();
        while (await r.ReadAsync(ct)) lus.Add((r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetDateTime(3)));
        return lus;
    }

    /// <summary>ExteliaAREdiSortant.ConstruireFichier : un accuse FW_ARFIC par fichier recu, une seule fois, depose dans <paramref name="dossierSortie"/>. <paramref name="types"/> : les
    /// fichiers accuses, ceux d'Infogreffe par defaut ; le type « ARGEN » a son propre message (DocapostAR).</summary>
    public static async Task<IReadOnlyList<FichierInfogreffeConstruit>> AccuserAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe, GreffeInfogreffe codes,
                                                                                      string schemas, string dossierSortie, Func<DateTime> horloge, CancellationToken ct,
                                                                                      IReadOnlyDictionary<string, TypeFichierInfogreffe>? types = null)
    {
        var fichiers = new List<FichierInfogreffeConstruit>();
        foreach (var recu in await SansAccuseAsync(commune, codes, ct, types))
        {
            ct.ThrowIfCancellationRequested();
            var (type, le) = ((types ?? Accuses)[recu.Edi], horloge());
            var generique = type.TypeFichier == "ARGEN";
            var octets = Document(generique ? "ARGEN" : "FW_ARFIC", generique ? null : SchemaAccuse, [new("version", generique ? "V2014.01" : "V2008.01"), new("emetteur", codes.CodeClient + codes.CodeAbonne), new("destinataire", type.Destinataire),
                new("dateHeureGenerationXml", le.ToString("s", C)), new("nomFichierRecu", recu.Nom), new("dateHeureFichierRecu", recu.Recu.ToString("s", C))]);
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            // Deux passages en meme temps : le second attend cette ligne, la trouve prise et ne fait rien.
            if (await ExecuterAsync(commune, tx, "UPDATE edi.FichierEntrant SET AccuseEnvoyeLe = @le WHERE Id = @id AND IdAccuseEnvoye IS NULL;", ct, ("@le", le), ("@id", recu.Id)) == 0) continue;
            fichiers.Add(await DeposerAsync(commune, tx, ouvrirCommune, greffe, codes, type, "xml", _ => (octets, Valider(octets, schemas, generique ? Path.Combine("EdiFluxGenerique", "argen.xsd") : SchemaAccuse)), [], dossierSortie, le, ct,
                id => ExecuterAsync(commune, tx, "UPDATE edi.FichierEntrant SET IdAccuseEnvoye = @a WHERE Id = @id;", ct, ("@a", id), ("@id", recu.Id))));
        }
        return fichiers;
    }
}

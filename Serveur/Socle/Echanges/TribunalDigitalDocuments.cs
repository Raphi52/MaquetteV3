using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES DOCUMENTS DU GREFFE VERS LE TRIBUNAL DIGITAL (lot 29 du plan-9ec7f16d, 25/12/2026).
//
// SOURCE (RIG v2) : Edi\DLL\EdiMetier\EdiFluxTRID. Cinq greffes s'en servent (3 599 documents d'octobre 2024 a fevrier 2026 dans EDI_GREFFE_2025) :
//   1. PREPARER (TRIDEdiSortantDETD.cs) : une edition produite depuis plus d'une heure et destinee au tribunal digital devient un envoi (etat 2) ;
//   2. CONSTRUIRE (TRIDEdiSortant.cs) : son XML TRID_ENVOI et son PDF ; les envois d'un greffe partent par zips de cent, deposes et NON ENVOYES ;
//   3. L'ACCUSE et le compte rendu du fichier (TRIDEdiEntrantAR.cs, ExteliaCTEdiEntrant.cs) ;
//   4. LE COMPTE RENDU de chaque document (TRIDEdiEntrantCR.cs) : depose au coffre (etat 4) ou refuse (etat 9 et son motif).
// Le suivi se lit dans l'ecran « Tribunal digital » (LecteurTribunalDigital.cs). RIG v2 garde aussi un flux sans contenu par envoi prepare
// (FLUX_TRID_DETD_ENVOI) : l'envoi lui-meme en est la trace, la V3 ne le double pas.
// ============================================================

/// <summary>Ce qu'un envoi dit de son document.</summary>
public sealed record DocumentTransmis(string Role, string NomAffaire, string Nature, bool Coffre, string Libelle, string? Siren, string? Idenum, string? SirenPartie)
{
    /// <summary>DETD_CNBF et DETD_IS_TD_CNBF (RIG v2 2026.6.5) : l'avocat joignable par son numero CNBF ; faux : l'annuaire des avocats ne le connait pas ; null : pas demande.</summary>
    public string? Cnbf { get; init; }
    public bool? ParCnbf { get; init; }
}

public static class DocumentsTribunalDigital
{
    public const string CodeEnvoi = "FLUX_TRID", CodeRetour = "FLUX_TRID_CR", CodeNumTransmission = "ENVOITRID", Plateforme = "TRID", Version = "V2018.01";

    /// <summary>TDE_ETAT : pret, envoye, depose, impossible a construire, refuse par le portail.</summary>
    private const string Pret = "2", Envoye = "3", Depose = "4", ErreurEnvoi = "8", Refuse = "9";

    private const string APreparer = """
        FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL AS t JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMNED = t.DETD_ID_DMNED
        WHERE t.DETD_ID_TDE IS NULL AND e.DMNED_PHASE_TRAITEMENT = 'E' AND ISNULL(e.DMNED_DATE_PRE_GENERATION, e.DMNED_DATE_CREATION) < DATEADD(hour, -1, @le)
        """;

    private static SqlCommand Commande(SqlConnection cn, SqlTransaction? tx, string sql, params (string Nom, object? Valeur)[] p)
    {
        var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (nom, valeur) in p)
            cmd.Parameters.Add(valeur is DateTime ? new SqlParameter(nom, SqlDbType.DateTime) { Value = valeur } : valeur is byte[] ? new SqlParameter(nom, SqlDbType.VarBinary, -1) { Value = valeur }
                : new SqlParameter(nom, valeur ?? DBNull.Value));
        return cmd;
    }

    private static async Task ExecuterAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params (string, object?)[] p)
    {
        await using var cmd = Commande(cn, tx, sql, p);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<List<int>> IdsAsync(SqlConnection cn, string sql, CancellationToken ct, params (string, object?)[] p)
    {
        await using var cmd = Commande(cn, null, sql, p);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var ids = new List<int>();
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    public static async Task<bool> DusAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, DateTime le, CancellationToken ct)
    {
        await using var cmd = Commande(baseGreffe, null, $"SELECT TOP (1) 1 WHERE EXISTS (SELECT 1 FROM v2.TRIBUNAL_DIGITAL_ENVOI WHERE TDE_ETAT = @e) OR EXISTS (SELECT 1 {APreparer})", ("@e", Pret), ("@le", le));
        return await cmd.ExecuteScalarAsync(ct) is not null || (await FluxSortants.AReunirAsync(commune, null, CodeEnvoi, [greffe], ct)).Count > 0;
    }

    // ================================================================================================= 1. PREPARER

    public static async Task PreparerAsync(SqlConnection baseGreffe, DistributeurNumeros numeros, DateTime le, CancellationToken ct)
    {
        foreach (var id in await IdsAsync(baseGreffe, $"SELECT t.DETD_ID_DETD {APreparer} ORDER BY t.DETD_ID_DETD", ct, ("@le", le)))
        {
            await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
            var geste = MessagesExtelia.Geste(baseGreffe, tx, le, numeros);
            var envoi = await geste.InsererAsync("v2.TRIBUNAL_DIGITAL_ENVOI", "TDE_ID_TDE", new Dictionary<string, object?> { ["TDE_ETAT"] = Pret }, ct);
            // Deux passages en meme temps : le second ne trouve plus la ligne libre et n'ecrit rien.
            await using var cmd = Commande(baseGreffe, tx, "UPDATE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL SET DETD_ID_TDE = @t WHERE DETD_ID_DETD = @id AND DETD_ID_TDE IS NULL", ("@t", envoi), ("@id", id));
            if (await cmd.ExecuteNonQueryAsync(ct) == 1) await tx.CommitAsync(ct);
        }
    }

    // ================================================================================================= 2. CONSTRUIRE

    /// <summary>ExtraireRig puis ConstruireFichier. Un envoi impossible passe a l'etat 8 et se dit ; les autres partent.</summary>
    public static async Task<IReadOnlyList<FichierTribunalDigital>> EnvoyerAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, SqlConnection baseGreffe, string greffe,
        ReglagesTribunalDigital reglages, string destinataire, DistributeurNumeros numeros, string dossierSortie, Func<DateTime> maintenant, CancellationToken ct)
    {
        var codes = reglages.Greffes.TryGetValue(greffe, out var c) ? c : throw new InvalidOperationException($"Le greffe {greffe} n'a pas ses codes Extelia (Echanges:TribunalDigital:{greffe}:CodeClient, CodeAbonne).");
        var schema = Path.Combine(reglages.DossierSchemas, "EdiTRID", "trid_envoi.xsd");
        await PreparerAsync(baseGreffe, numeros, maintenant(), ct);
        var resultats = new List<FichierTribunalDigital>();
        foreach (var id in await IdsAsync(baseGreffe, "SELECT TDE_ID_TDE FROM v2.TRIBUNAL_DIGITAL_ENVOI WHERE TDE_ETAT = @e ORDER BY TDE_ID_TDE", ct, ("@e", Pret)))
        {
            var le = maintenant();
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            // Le numero du flux est le numero de l'envoi : il faut l'inscrire avant d'ecrire son XML.
            var numero = await FluxSortants.EcrireAsync(commune, tx, CodeEnvoi, greffe, id, EtatsFluxSortant.ErreurExtraction, null, "XML", null, null, le, ct);
            string? erreur = null, role = null;
            try
            {
                var (document, pdf) = await LireAsync(baseGreffe, numeros, id, le, ct);
                role = document.Role;
                var nom = NomPiece(codes, 1, le, 2, "pdf");
                var octets = MessagesExtelia.Ecrire(Composer([(document, numero, nom)], codes, destinataire, le));
                if (MessagesExtelia.Valider(octets, schema) is { } invalide) throw new InvalidOperationException("Erreur lors de la vérification du Xsd, " + invalide);
                await ExecuterAsync(commune, tx, """
                    UPDATE edi.FluxSortant SET Etat = @etat, Flux = @x, Reference = @ref, Erreur = NULL WHERE Id = @id; DELETE FROM edi.PieceJointeSortant WHERE IdFlux = @id;
                    INSERT INTO edi.PieceJointeSortant (IdFlux, Nom, Type, Contenu, CreeLe) VALUES (@id, @nom, 'PDF', @pdf, @le);
                    """, ct, ("@etat", EtatsFluxSortant.Extrait), ("@x", octets), ("@ref", FluxEntrants.Couper(Reference(document), FluxEntrants.LongueurReference)), ("@id", numero), ("@nom", nom), ("@pdf", pdf), ("@le", le));
            }
            catch (Exception e) when (e is InvalidOperationException or InvalidDataException or XmlException)
            {
                erreur = e.Message;
                await ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Erreur = @m WHERE Id = @id", ct, ("@m", "Erreur lors de la construction du flux : " + erreur), ("@id", numero));
            }
            // La base commune d'abord : une coupure entre les deux laisse l'envoi « pret », et son flux deja la est repris, jamais perdu.
            await tx.CommitAsync(ct);
            if (erreur is null)
                await ExecuterAsync(baseGreffe, null, "UPDATE v2.TRIBUNAL_DIGITAL_ENVOI SET TDE_ETAT = @e, TDE_NUM_AFFAIRE = @r, TDE_NUMEROS_ENVOI = @n, TDE_DATE_ENVOI = @le WHERE TDE_ID_TDE = @id", ct,
                    ("@e", Envoye), ("@r", role), ("@n", numero.ToString(CultureInfo.InvariantCulture)), ("@le", le), ("@id", id));
            else
            {
                await ExecuterAsync(baseGreffe, null, "UPDATE v2.TRIBUNAL_DIGITAL_ENVOI SET TDE_ETAT = @e WHERE TDE_ID_TDE = @id", ct, ("@e", ErreurEnvoi), ("@id", id));
                resultats.Add(new FichierTribunalDigital(null, null, null, [id], $"Tribunal digital, envoi de document {id} : {erreur}"));
            }
        }

        while (true)
        {
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var flux = (await FluxSortants.AReunirAsync(commune, tx, CodeEnvoi, [greffe], ct)).Take(SaisinesTribunalDigital.Paquet).ToList();
            if (flux.Count == 0) return resultats;
            var le = maintenant();
            var numero = await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, CodeNumTransmission, greffe, ct);
            var doc = Entete(codes, destinataire, le);
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                void Ranger(string nom, byte[] octets) { using var s = zip.CreateEntry(nom, CompressionLevel.Optimal).Open(); s.Write(octets); }
                var sequence = 2;
                foreach (var f in flux)
                {
                    var envoi = (XmlElement)doc.DocumentElement!.AppendChild(doc.ImportNode(MessagesExtelia.Lire(f.Flux).DocumentElement!.SelectSingleNode("envoi")!, true))!;
                    await using var lire = Commande(commune, tx, "SELECT TOP (1) Contenu FROM edi.PieceJointeSortant WHERE IdFlux = @f ORDER BY Id", ("@f", f.Id));
                    var pdf = await lire.ExecuteScalarAsync(ct) as byte[] ?? throw new InvalidOperationException($"Tribunal digital : le document du flux {f.Id} n'est plus dans la base commune");
                    // L'extension est ici le type de la piece, « PDF » en capitales.
                    var nom = NomPiece(codes, numero, le, sequence++, "PDF");
                    envoi.SelectSingleNode("envoiPieceJointe/fichierPieceJointe")!.InnerText = nom;
                    await ExecuterAsync(commune, tx, "UPDATE edi.PieceJointeSortant SET Nom = @n WHERE IdFlux = @f", ct, ("@n", nom), ("@f", f.Id));
                    Ranger(nom, pdf);
                }
                var technique = MessagesExtelia.Ecrire(doc);
                if (MessagesExtelia.Valider(technique, schema) is { } invalide) throw new InvalidOperationException("Tribunal digital, fichier de documents : erreur lors de la vérification du Xsd, " + invalide);
                Ranger(DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, le, "XMLTC", 1, Plateforme, "xml"), technique);
            }
            var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, CodeEnvoi, "ZIP", reglages.IdfCft, le, ct);
            Directory.CreateDirectory(dossierSortie);
            var chemin = Path.Combine(dossierSortie, DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, le, "ENVOI", -1, Plateforme, "zip"));
            await FluxSortants.FinirFichierAsync(commune, tx, idFichier, Path.GetFileName(chemin), ms.ToArray(), chemin, [.. flux.Select(f => f.Id)], le, ct);
            await File.WriteAllBytesAsync(chemin, ms.ToArray(), ct);
            await tx.CommitAsync(ct);
            resultats.Add(new FichierTribunalDigital(idFichier, Path.GetFileName(chemin), chemin, [.. flux.Select(f => f.RigId ?? 0)], null));
        }
    }

    internal static string NomPiece(GreffeInfogreffe codes, int numero, DateTime le, int sequence, string extension)
        => DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, le, "PIJTE", sequence, Plateforme, extension);

    internal static string Reference(DocumentTransmis d) => $"Affaire : {d.Role} / Nature Doc : {d.Nature}";

    private static XmlDocument Entete(GreffeInfogreffe codes, string destinataire, DateTime le)
    {
        var doc = new XmlDocument { XmlResolver = null };
        doc.AppendChild(doc.CreateXmlDeclaration("1.0", "utf-8", ""));
        var racine = MessagesExtelia.Noeud(doc, "TRID_ENVOI");
        MessagesExtelia.Ajouter(racine, "version", Version);
        MessagesExtelia.Ajouter(racine, "emetteur", codes.CodeClient + codes.CodeAbonne);
        MessagesExtelia.Ajouter(racine, "destinataire", destinataire);
        MessagesExtelia.Ajouter(racine, "dateHeureGenerationXml", le);
        return doc;
    }

    private static string Remplacer(string texte, string interdits) => string.Concat(texte.Select(c => interdits.Contains(c) ? '_' : c));

    /// <summary>_CreerTRID : l'identifiant, les donnees de l'affaire et du destinataire, puis la piece. Aucune ecriture.</summary>
    internal static XmlDocument Composer(IReadOnlyList<(DocumentTransmis Document, int Numero, string Fichier)> envois, GreffeInfogreffe codes, string destinataire, DateTime le)
    {
        var doc = Entete(codes, destinataire, le);
        foreach (var (d, numero, fichier) in envois)
        {
            var envoi = MessagesExtelia.Noeud(doc.DocumentElement!, "envoi");
            var identifiant = MessagesExtelia.Noeud(envoi, "identifiantEnvoi");
            MessagesExtelia.Ajouter(identifiant, "codePartenaireEmetteur", "G" + codes.CodeGreffeExtelia);
            MessagesExtelia.Ajouter(identifiant, "typeEnvoi", "JUDICIAIRE");
            MessagesExtelia.Ajouter(identifiant, "numeroEnvoi", numero.ToString(CultureInfo.InvariantCulture));
            void Donnee(string code, string valeur)
            {
                var n = MessagesExtelia.Noeud(envoi, "donneeFonctionnelle");
                MessagesExtelia.Ajouter(n, "codeDonnee", code);
                MessagesExtelia.Ajouter(n, "valeurDonnee", valeur);
            }
            // Ni SIREN ni IDENUM : la donnee manque, comme dans RIG v2 (un avocat connu par son seul CNBF).
            void Personne(string qui, string? siren) { if (!string.IsNullOrEmpty(siren)) Donnee(qui + "_SIREN", siren); else if (!string.IsNullOrEmpty(d.Idenum)) Donnee(qui + "_IDENUM", d.Idenum); }
            Donnee("NUMERO_AFFAIRE", d.Role);
            Donnee("NOM_AFFAIRE", Remplacer(d.NomAffaire, "!{}|;:/\\"));
            Donnee("ANNEE_CREATION_AFF", d.Role.Length > 4 ? d.Role[..4] : d.Role);
            // Au coffre, la partie est celle de la procedure ; a defaut celle a qui on ecrit, sauf un avocat que l'annuaire CNBF a traite (_CreerTRID, 2026.6.5). Transmis au portail, celle a qui on ecrit.
            Personne("PARTIE", !d.Coffre ? d.Siren : !string.IsNullOrEmpty(d.SirenPartie) ? d.SirenPartie : d.ParCnbf is null ? d.Siren : null);
            if (d.Coffre && d.ParCnbf == true) Donnee("DESTINATAIRE_CNBF", d.Cnbf ?? "");
            else if (d.Coffre) Personne("DESTINATAIRE", d.Siren);
            var piece = MessagesExtelia.Noeud(envoi, "envoiPieceJointe");
            MessagesExtelia.Ajouter(piece, "action", d.Coffre ? "DEPOSE_COFFRE" : "TRANSMISSION");
            MessagesExtelia.Ajouter(piece, "typePieceJointe", d.Nature);
            MessagesExtelia.Ajouter(piece, "formatPieceJointe", "PDF");
            MessagesExtelia.Ajouter(piece, "fichierPieceJointe", fichier);
            if (d.Coffre) MessagesExtelia.Ajouter(piece, "nomPieceJointeDansCoffre", Remplacer($"{d.Role}_{d.Nature}_{d.Libelle}.pdf", "/\\:*?|"));
        }
        return doc;
    }

    /// <summary>L'affaire de l'edition, par ce qu'elle designe (_GetEntiteJudiciaireFromDemandeEdition) : la table, sa cle, et l'affaire ou l'evenement qu'elle porte.</summary>
    private static (string Sql, bool Evenement)? Source(string code) => code switch
    {
        "INSTANCE" => ("SELECT TOP (1) 'I', INSTN_ID_INSTN FROM v2.INSTANCE WHERE INSTN_NUMERO_SOURCE = @v", false),
        "PROC_COLL" => ("SELECT TOP (1) 'C', PRCLL_ID_PRCLL FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_NUMERO_SOURCE = @v", false),
        "PREVENTION" => ("SELECT TOP (1) 'P', PREVE_ID_PREVE FROM v2.PREVENTION WHERE PREVE_NUMERO_SOURCE = @v", false),
        "MESURE" => ("SELECT TOP (1) 'M', MSINS_ID_MSINS FROM v2.MESURE WHERE MSINS_NUMERO_SOURCE = @v", false),
        "DECI_JUDICIAIRE" => ("SELECT TOP (1) 'I', DCJDC_ID_INSTN FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_NUMERO_SOURCE = @v", false),
        "DECISION_JUD" or "REDA_DECI_JUD" => ("SELECT 'I', DCJDC_ID_INSTN FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = TRY_CONVERT(int, @v)", false),
        "VIDIGED_INDEX" => ("""
            SELECT CASE VGIDX_TYPE_ENTITE WHEN 'INSTANCE' THEN 'I' WHEN 'PROCEDURE_COLLECTIVE' THEN 'C' WHEN 'PREVENTION' THEN 'P' WHEN 'MESURE' THEN 'M' END, VGIDX_ID_ENTITE
            FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_VGIDX = TRY_CONVERT(int, @v)
            """, false),
        "EVT_PROC" => ("SELECT TOP (1) EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_NUMERO_SOURCE = @v", true),
        "DEPOT_PC" => ("SELECT TOP (1) DPTPC_ID_EVNPR FROM v2.DEPOT_PC WHERE DPTPC_NUMERO_SOURCE = @v", true),
        "BODACC" => ("SELECT TOP (1) BDCCR_ID_EVNPR FROM v2.BODACC WHERE BDCCR_NUMERO_SOURCE = @v", true),
        "PUBLICITE" => ("SELECT TOP (1) PBLCT_ID_EVNPR FROM v2.PUBLICITE WHERE PBLCT_NUMERO_SOURCE = @v", true),
        "CJ" => ("SELECT TOP (1) IdEvenement FROM rcs.DemandeCasier WHERE NumeroSource = @v", true),
        _ => null,
    };

    /// <summary>L'affaire d'une edition : son numero, son nom et, pour une procedure ou une prevention, le SIREN de l'entreprise.</summary>
    internal static async Task<(string Role, string Nom, string? Siren)> AffaireAsync(GesteEnCours geste, string code, string valeur, CancellationToken ct)
    {
        if (Source(code) is not { } source) throw new InvalidOperationException($"Le CODE_ENTITE_SOURCE '{code}' n'est pas géré");
        var sql = source.Evenement ? $"""
            SELECT TOP (1) CASE WHEN EVNPR_ID_INSTN IS NOT NULL THEN 'I' WHEN EVNPR_ID_PRCLL IS NOT NULL THEN 'C' WHEN EVNPR_ID_PREVE IS NOT NULL THEN 'P' WHEN EVNPR_ID_MSINS IS NOT NULL THEN 'M' END,
                   COALESCE(EVNPR_ID_INSTN, EVNPR_ID_PRCLL, EVNPR_ID_PREVE, EVNPR_ID_MSINS)
            FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = ({source.Sql})
            """ : source.Sql;
        (string Type, int Id)? cible = null;
        await using (var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0) && !r.IsDBNull(1)) cible = (r.GetString(0), r.GetInt32(1));
        if (cible is not { } affaire) throw new InvalidOperationException($"Aucune entité trouvée pour le couple CODE_ENTITE_SOURCE/VALEUR_ID_SOURCE ({code}/{valeur})");

        string? role = null, nom = null, siren = null;
        // Une procedure sans numero porte celui de sa premiere affaire enrolee (_GetNumeroRole).
        var lire = affaire.Type switch
        {
            "I" => "SELECT INSTN_NUM_ROLE, CONVERT(varchar(12), INSTN_ID_INSTN), NULL FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @id",
            "M" => "SELECT MSINS_NUM_MESURE, CONVERT(varchar(12), MSINS_ID_INSTN), NULL FROM v2.MESURE WHERE MSINS_ID_MSINS = @id",
            "C" => """
                SELECT ISNULL(NULLIF(p.PRCLL_NUM_PC, ''), (SELECT TOP (1) i.INSTN_NUM_ROLE FROM v2.INSTANCE AS i WHERE i.INSTN_ID_PRCLL = p.PRCLL_ID_PRCLL ORDER BY i.INSTN_DATE_ENROLEMENT, i.INSTN_ID_INSTN)),
                       p.PRCLL_NOM_AFFAIRE, CASE WHEN d.Id IS NOT NULL THEN d.Siren ELSE n.Siren END
                FROM v2.PROCEDURE_COLLECTIVE AS p LEFT JOIN rcs.Dossier AS d ON d.Id = p.PRCLL_ID_DSRCS LEFT JOIN rcs.NonInscrit AS n ON n.Id = p.PRCLL_ID_NINSC WHERE p.PRCLL_ID_PRCLL = @id
                """,
            _ => """
                SELECT ISNULL(NULLIF(p.PREVE_NUM_PRV, ''), (SELECT TOP (1) i.INSTN_NUM_ROLE FROM v2.INSTANCE AS i WHERE i.INSTN_ID_PREVE = p.PREVE_ID_PREVE ORDER BY i.INSTN_DATE_ENROLEMENT, i.INSTN_ID_INSTN)),
                       p.PREVE_NOM_AFFAIRE, CASE WHEN d.Id IS NOT NULL THEN d.Siren ELSE n.Siren END
                FROM v2.PREVENTION AS p LEFT JOIN rcs.Dossier AS d ON d.Id = p.PREVE_ID_DSRCS LEFT JOIN rcs.NonInscrit AS n ON n.Id = p.PREVE_ID_NINSC WHERE p.PREVE_ID_PREVE = @id
                """,
        };
        await using (var r = await geste.LireAsync(lire, ct, new SqlParameter("@id", affaire.Id)))
            if (await r.ReadAsync(ct)) (role, nom, siren) = ((r[0] as string)?.Trim(), r[1] as string, (r[2] as string)?.Trim());
        // Le nom d'une affaire est refait de ses premieres parties, pas lu dans son nom courant (Instance.GetNomCourantInstance).
        if (affaire.Type is "I" or "M")
        {
            await using var r = await geste.LireAsync("""
                SELECT (SELECT TOP (1) PRT_DESIGNATION FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE LIKE 'D%' ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT),
                       (SELECT TOP (1) PRT_DESIGNATION FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE LIKE 'F%' ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT)
                """, ct, new SqlParameter("@i", int.TryParse(nom, out var instance) ? instance : DBNull.Value));
            await r.ReadAsync(ct);
            nom = CreationV2.NomCourant(r[0] as string, r[1] as string);
        }
        if (string.IsNullOrEmpty(role)) throw new InvalidOperationException("Il n'y a pas de numéro d'affaire trouvé pour l'édition");
        return (role, nom ?? "", siren);
    }

    /// <summary>L'envoi <paramref name="id"/> et son PDF, revetu de son tampon de copie conforme.</summary>
    private static async Task<(DocumentTransmis Document, byte[] Pdf)> LireAsync(SqlConnection baseGreffe, DistributeurNumeros numeros, int id, DateTime le, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        var geste = MessagesExtelia.Geste(baseGreffe, tx, le, numeros);
        string code, valeur, libelle, document, tampon;
        string? siren, idenum, nature, cnbf = null;
        bool coffre;
        bool? parCnbf = null;
        // Une base reprise d'un RIG v2 d'avant la 2026.6.5 n'a pas les deux colonnes de l'annuaire des avocats.
        var avecCnbf = (await geste.ColonnesAsync("v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL", ct)).IsSupersetOf(["DETD_CNBF", "DETD_IS_TD_CNBF"]);
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) ISNULL(e.DMNED_CODE_ENTITE_SOURCE, ''), ISNULL(e.DMNED_VALEUR_ID_SOURCE, ''), ISNULL(e.DMNED_LIBELLE_DOCUMENT, ''), ISNULL(e.DMNED_NUM_DOCUMENT_EDITION, ''), ISNULL(e.DMNED_PARAMETRAGE_COPIE_CONFORME, ''),
                   NULLIF(t.DETD_SIREN, ''), NULLIF(t.DETD_IDENUM_ID, ''), n.TRDNC_VALEUR, ISNULL(n.TRDNC_ENVOI_COFFRE, 0),
                   {(avecCnbf ? "t.DETD_CNBF, t.DETD_IS_TD_CNBF" : "NULL, NULL")}
            FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL AS t JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMNED = t.DETD_ID_DMNED
            LEFT JOIN v2.TRIBUNAL_DIGITAL_NATURE_DOC AS n ON n.TRDNC_VALEUR = e.DMNED_TRIBUNAL_DIGITAL_NATURE_DOC WHERE t.DETD_ID_TDE = @id ORDER BY t.DETD_ID_DETD
            """, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Aucune édition associée à l'envoi {id}");
            (code, valeur, libelle, document, tampon) = (r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetString(2), r.GetString(3).Trim(), r.GetString(4).Trim());
            (siren, idenum, nature, coffre) = (r[5] as string, r[6] as string, r[7] as string, r.GetBoolean(8));
            (cnbf, parCnbf) = (r[9] as string, r[10] as bool?);
        }
        var (role, nom, sirenPartie) = await AffaireAsync(geste, code, valeur, ct);
        if (siren is null && idenum is null) throw new InvalidOperationException("Le SIREN ou l'identité numérique du destinataire est obligatoire");
        if (nature is null) throw new InvalidOperationException("La nature du document est obligatoire");
        byte[]? archive, versionPdf;
        string nomFichier;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_FICHIER_PDF, CASE WHEN GDRG_DATE_FICHIER_PDF > GDRG_DATE_ARCHIVAGE THEN 1 ELSE 0 END FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @d
            """, ct, new SqlParameter("@d", document)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Le document {document} n'est pas dans la GED du greffe");
            (archive, nomFichier, versionPdf) = (r[0] as byte[], r[1].ToString()!, r.GetInt32(3) == 1 ? r[2] as byte[] : null);
        }
        var pdf = await PdfDuDocumentAsync(archive, nomFichier, versionPdf, ct);
        var (revetu, motif) = await TamponCopieConforme.AppliquerAsync(baseGreffe, tx, tampon, pdf, ct);
        return (new DocumentTransmis(role, nom, nature.Trim(), coffre, libelle, siren?.Trim(), idenum?.Trim(), sirenPartie) { Cnbf = cnbf?.Trim(), ParCnbf = parCnbf }, revetu ?? throw new InvalidOperationException(motif));
    }

    /// <summary>Le PDF d'un document de la GED : sa version a jour, lui-meme, ou celui que le convertisseur du serveur (Aspose, le moteur de RIG v2) tire d'un document Word. Les courriers que
    /// RIG v2 destine au portail sont tous des .doc sans version PDF (les 8 de RIG_DEV).</summary>
    internal static async Task<byte[]> PdfDuDocumentAsync(byte[]? archive, string nom, byte[]? versionPdf, CancellationToken ct)
    {
        if (versionPdf is null && archive is not null && FichierGed.Extraire(archive, nom, out _) is { } fichier && fichier.AsSpan().StartsWith<byte>([0xD0, 0xCF, 0x11, 0xE0]))
            return await Editions.CourrierLrar.PdfAsync(fichier, ct);
        return Plieuse.Ouvrir(archive, nom, versionPdf, versionPdf is not null).Pdf;
    }

    // ================================================================================================= 4. LE COMPTE RENDU DU PORTAIL

    /// <summary>TraiterFichier : un flux par document, relie a l'envoi qu'il concerne ; un document que la V3 n'a pas envoye reste en erreur, les autres passent.</summary>
    internal static async Task RecevoirRetourAsync(SqlConnection commune, SqlTransaction tx, int idFichier, string greffe, byte[] contenu, DateTime le, CancellationToken ct)
    {
        var total = MessagesExtelia.Lire(contenu).DocumentElement!.SelectNodes("compteRenduEnvoi")!.Count;
        for (var i = 0; i < total; i++)
        {
            var unitaire = MessagesExtelia.Lire(contenu);
            var tous = unitaire.DocumentElement!.SelectNodes("compteRenduEnvoi")!.Cast<XmlNode>().ToList();
            foreach (var autre in tous.Where((_, j) => j != i)) unitaire.DocumentElement.RemoveChild(autre);
            var numero = MessagesExtelia.Valeur(tous[i], "identifiantEnvoi/numeroEnvoi");
            var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, CodeRetour, greffe, "XML", MessagesExtelia.Ecrire(unitaire), null, "N° Envoi : " + numero, le, ct);
            await ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET IdFluxReponse = @f WHERE CONVERT(varchar(12), Id) = @n AND CodeEdi = @edi AND CodeGreffe = @g", ct,
                ("@f", flux), ("@n", numero), ("@edi", CodeEnvoi), ("@g", greffe));
        }
    }

    /// <summary>_Integration : l'envoi est depose, ou refuse avec son motif, porte aussi sur le flux envoye.</summary>
    internal static async Task<(int Ligne, string Suite)> RetourAsync(SqlConnection commune, GesteEnCours geste, FluxEntrantAIntegrer flux, CancellationToken ct)
    {
        var racine = MessagesExtelia.Lire(flux.Flux ?? []).DocumentElement;
        var retour = racine?.SelectSingleNode("compteRenduEnvoi") ?? throw new InvalidOperationException("Impossible de lire le compte rendu d'envoi");
        var (numero, action, etat) = (MessagesExtelia.Valeur(retour, "identifiantEnvoi/numeroEnvoi"), MessagesExtelia.Valeur(retour, "action"), MessagesExtelia.Valeur(retour, "etatTraitementSes/codeEtat"));
        (int Id, string Role)? envoi = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) TDE_ID_TDE, ISNULL(TDE_NUM_AFFAIRE, '') FROM v2.TRIBUNAL_DIGITAL_ENVOI WHERE TDE_NUMEROS_ENVOI = @n ORDER BY TDE_ID_TDE", ct, new SqlParameter("@n", numero)))
            if (await r.ReadAsync(ct)) envoi = (r.GetInt32(0), r.GetString(1));
        if (envoi is not { } e) throw new InvalidOperationException($"Il n'existe pas d'enregistrement dans la table TRIBUNAL_DIGITAL_ENVOI pour le numéro d'envoi {numero}");
        var motif = etat == "OK" ? null : "Erreur SES : " + string.Join("\r\n", retour.SelectNodes("etatTraitementSes/erreurEnvoi")!.Cast<XmlNode>().Select(x => MessagesExtelia.Valeur(x, "libelleErreur")));
        await geste.EcrireAsync("UPDATE v2.TRIBUNAL_DIGITAL_ENVOI SET TDE_DATE_CR = @le, TDE_ACTION = @a, TDE_ETAT = @e, TDE_ERREUR_SES = ISNULL(@m, TDE_ERREUR_SES) WHERE TDE_ID_TDE = @id", ct,
            new SqlParameter("@le", SqlDbType.DateTime) { Value = (object?)MessagesExtelia.Date(racine, "dateHeureGenerationXml") ?? DBNull.Value }, new SqlParameter("@a", action),
            new SqlParameter("@e", etat == "OK" ? Depose : Refuse), new SqlParameter("@m", SqlDbType.NVarChar, -1) { Value = (object?)motif ?? DBNull.Value }, new SqlParameter("@id", e.Id));
        if (motif is not null)
            await ExecuterAsync(commune, null, "UPDATE edi.FluxSortant SET Etat = @e, Erreur = @m WHERE IdFluxReponse = @f", ct, ("@e", EtatsFluxSortant.ErreurIntegration), ("@m", motif), ("@f", flux.Id));
        return (e.Id, $" / {e.Role} / {action} / {etat}");
    }

    /// <summary>TRIDEdiEntrantAR : l'accuse du fichier date chacun de ses documents.</summary>
    internal static async Task AccuseAsync(SqlConnection commune, GesteEnCours geste, int idFichier, DateTime recu, CancellationToken ct)
    {
        var ids = new List<int>();
        await using (var cmd = Commande(commune, null, "SELECT RigId FROM edi.FluxSortant WHERE IdFichier = @f AND RigId IS NOT NULL", ("@f", idFichier)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        await geste.EcrireAsync("UPDATE v2.TRIBUNAL_DIGITAL_ENVOI SET TDE_DATE_SES_AR = @le WHERE TDE_ID_TDE IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@ids, ',') WHERE value <> '')", ct,
            new SqlParameter("@le", SqlDbType.DateTime) { Value = recu }, new SqlParameter("@ids", string.Join(',', ids)));
    }
}

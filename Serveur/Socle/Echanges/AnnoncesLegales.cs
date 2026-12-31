using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// LES ANNONCES LEGALES DES PROCEDURES (lot 17 du plan-9ec7f16d). SOURCE (RIG v2) : Edi\DLL\EdiMetier\EdiJalJud (EDI « JAL_JUD »).
//   ENVOI : chaque bordereau pret (BORDEREAU_JAL.BRDRJ_ETAT_XML = '2') part seul, dans un fichier « ITPCL<greffe>_<journal>_<date><rang du jour>.xml » ;
//   RETOUR : un zip du journal dit la parution et la facture de chaque annonce, avec leurs PDF (un meme PDF sert a plusieurs annonces).
// LA V3 DEPOSE le fichier dans un sous-dossier au nom du journal et n'envoie rien. RIG v2 le met dans le dossier FTP du journal.
// ECARTS VOULUS : un retour sans montant ni devise, que le schema permet, est integre (RIG v2 l'arrete sur une reference nulle) ; les courriels
// (fichier parti, retour integre, retour recu deux fois) ne partent pas : un retour recu deux fois est dit au journal technique.
public sealed record ReglagesAnnoncesLegales(string DossierSchemas, string VersionSchema)
{
    public string SchemaEnvoi => Path.Combine(DossierSchemas, "JAL", $"schema_parution_JAL_{VersionSchema}.xsd");
    public string SchemaRetour => Path.Combine(DossierSchemas, "JAL", "schema_retour_parution_JAL_V01.xsd");
}

/// <summary>Un fichier construit (<paramref name="Chemin"/>), ou le bordereau que RIG v2 aurait refuse aussi (<paramref name="Erreur"/>).</summary>
public sealed record FichierAnnonces(int Bordereau, string? Nom, string? Chemin, string? Erreur, BordereauEnvoye? Envoye = null);

public static class AnnoncesLegales
{
    public const string CodeEdi = "JAL_JUD";
    private const string EtatPret = "2", EtatParti = "3", EtatPublie = "5";

    // ================================================================================================= L'ENVOI

    public static async Task<bool> BordereauxDusAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM v2.BORDEREAU_JAL WHERE BRDRJ_ETAT_XML = @e", baseGreffe);
        cmd.Parameters.AddWithValue("@e", EtatPret);
        return await cmd.ExecuteScalarAsync(ct) is not null || (await FluxSortants.AReunirAsync(commune, null, CodeEdi, [greffe], ct)).Count > 0;
    }

    /// <summary>_GenererXmlParution : l'en-tete du greffe devant la liste d'avis du bordereau, l'indentation et l'absence de declaration de RIG v2.</summary>
    public static byte[] Composer(string listeAvis, string version, int numeroTransmission, DateTime le, string greffe)
        => new UTF8Encoding(false).GetBytes(new XDocument(new XElement("ParutionJAL_XML", new XAttribute(XNamespace.Xmlns + "xsi", "http://www.w3.org/2001/XMLSchema-instance"),
            new XElement("versionSchema", version), new XElement("numeroTransmission", numeroTransmission), new XElement("dateHeureEmission", le.ToString("s", CultureInfo.InvariantCulture)),
            new XElement("emetteurTransmission", "Intergreffe"), new XElement("emetteurGreffe", greffe), new XElement("modeFacturation", "M"), XElement.Parse(listeAvis))).ToString());

    /// <summary>ExtraireRig puis ConstruireFichier : un flux et un fichier par bordereau pret, deposes et NON ENVOYES.</summary>
    public static async Task<IReadOnlyList<FichierAnnonces>> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, ReglagesAnnoncesLegales reglages, string dossierSortie,
        Func<DateTime> maintenant, CancellationToken ct)
    {
        var resultats = new List<FichierAnnonces>();
        var prets = new List<(int Id, string? Numero, string? Avis)>();
        await using (var cmd = new SqlCommand("SELECT BRDRJ_ID_BRDRJ, BRDRJ_NUM_BORDEREAU, BRDRJ_DONNEES_XML FROM v2.BORDEREAU_JAL WHERE BRDRJ_ETAT_XML = @e ORDER BY BRDRJ_ID_BRDRJ", baseGreffe))
        {
            cmd.Parameters.AddWithValue("@e", EtatPret);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) prets.Add((r.GetInt32(0), r[1] as string, r[2] as string));
        }
        foreach (var (id, numero, avis) in prets)
        {
            var le = maintenant();
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var idFlux = await FluxSortants.EcrireAsync(commune, tx, CodeEdi, greffe, id, EtatsFluxSortant.Extrait, null, "XML", numero, null, le, ct);
            byte[] octets;
            try { octets = Composer(avis ?? "", reglages.VersionSchema, idFlux, le, greffe); }
            catch (XmlException e)
            {
                // RIG v2 annule tout et retente au passage suivant : le bordereau reste pret.
                await tx.RollbackAsync(ct);
                resultats.Add(new FichierAnnonces(id, null, null, $"Annonces légales, bordereau {numero} : ses annonces ne sont pas un XML lisible ({e.Message})"));
                continue;
            }
            await FluxSortants.EcrireAsync(commune, tx, CodeEdi, greffe, id, EtatsFluxSortant.Extrait, octets, "XML", numero, null, le, ct);
            await using (var maj = new SqlCommand("UPDATE v2.BORDEREAU_JAL SET BRDRJ_DATE_CREA_XML = @le, BRDRJ_ETAT_XML = @e WHERE BRDRJ_ID_BRDRJ = @id", baseGreffe))
            {
                maj.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = le });
                maj.Parameters.AddWithValue("@e", EtatParti);
                maj.Parameters.AddWithValue("@id", id);
                await maj.ExecuteNonQueryAsync(ct);
            }
            await tx.CommitAsync(ct);
        }

        foreach (var flux in await FluxSortants.AReunirAsync(commune, null, CodeEdi, [greffe], ct))
        {
            var (le, id) = (maintenant(), flux.RigId ?? 0);
            var journal = await JournalAsync(baseGreffe, id, ct);
            var erreur = journal is null ? "Erreur lors de la création du nom de fichier : le journal de ce bordereau n'a pas de nom d'échange (DESTINATAIRE_INSTITUTIONNEL.DTINS_NOM_JAL_EDI)"
                : MessagesExtelia.Valider(flux.Flux ?? [], reglages.SchemaEnvoi) is { } invalide ? $"La publicité créée n'est pas conforme au schéma ({Path.GetFileName(reglages.SchemaEnvoi)}) : {invalide}" : null;
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            // Le rang du jour, tous greffes confondus ; le verrou empeche deux greffes de prendre le meme.
            int rang;
            await using (var cmd = new SqlCommand("SELECT COUNT(*) + 1 FROM edi.FichierSortant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @edi AND CreeLe > @jour", commune, tx))
            {
                cmd.Parameters.AddWithValue("@edi", CodeEdi);
                cmd.Parameters.Add(new SqlParameter("@jour", SqlDbType.DateTime2) { Value = le.Date });
                rang = (int)(await cmd.ExecuteScalarAsync(ct))!;
            }
            var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, CodeEdi, "XML", null, le, ct);
            if (erreur is not null)
            {
                await using var cmd = new SqlCommand("""
                    UPDATE edi.FichierSortant SET Etat = @ef, Erreur = @m WHERE Id = @f;
                    UPDATE edi.FluxSortant SET Etat = @dans, IdFichier = @f, FichierLe = @le WHERE Id = @id;
                    """, commune, tx);
                foreach (var (nom, v) in new (string, object)[] { ("@ef", EtatsFichierSortant.ErreurConstruction), ("@m", erreur), ("@f", idFichier), ("@dans", EtatsFluxSortant.DansFichier), ("@id", flux.Id) }) cmd.Parameters.AddWithValue(nom, v);
                cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = le });
                await cmd.ExecuteNonQueryAsync(ct);
                await tx.CommitAsync(ct);
                resultats.Add(new FichierAnnonces(id, null, null, $"Annonces légales, bordereau {id} : {erreur}"));
                continue;
            }
            var nomFichier = $"ITPCL{greffe}_{journal}_{le.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}{rang:D4}.xml";
            var dossier = Path.Combine(dossierSortie, journal!);
            Directory.CreateDirectory(dossier);
            var chemin = Path.Combine(dossier, nomFichier);
            await FluxSortants.FinirFichierAsync(commune, tx, idFichier, nomFichier, flux.Flux!, chemin, [flux.Id], le, ct);
            await File.WriteAllBytesAsync(chemin, flux.Flux!, ct);
            await tx.CommitAsync(ct);
            resultats.Add(new FichierAnnonces(id, nomFichier, chemin, null, await EnvoyeAsync(baseGreffe, id, nomFichier, ct)));
        }
        return resultats;
    }

    /// <summary>Ce que le courriel au journal dit de ce bordereau.</summary>
    private static async Task<BordereauEnvoye> EnvoyeAsync(SqlConnection baseGreffe, int bordereau, string fichier, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT ISNULL(b.BRDRJ_NB_ANNONCES, 0), ISNULL(d.DTINS_NOM_JAL_EDI, ''), d.DTINS_ADRESSE_MAIL FROM v2.BORDEREAU_JAL AS b LEFT JOIN v2.DESTINATAIRE_INSTITUTIONNEL AS d ON d.DTINS_CODE = b.BRDRJ_DESTINATAIRE WHERE b.BRDRJ_ID_BRDRJ = @id
            """, baseGreffe);
        cmd.Parameters.AddWithValue("@id", bordereau);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return new BordereauEnvoye(fichier, Convert.ToInt32(r[0], CultureInfo.InvariantCulture), r.GetString(1).Trim(), (r[2] as string)?.Trim());
    }

    private static async Task<string?> JournalAsync(SqlConnection baseGreffe, int bordereau, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT d.DTINS_NOM_JAL_EDI FROM v2.BORDEREAU_JAL AS b JOIN v2.DESTINATAIRE_INSTITUTIONNEL AS d ON d.DTINS_CODE = b.BRDRJ_DESTINATAIRE WHERE b.BRDRJ_ID_BRDRJ = @id", baseGreffe);
        cmd.Parameters.AddWithValue("@id", bordereau);
        return await cmd.ExecuteScalarAsync(ct) is string { Length: > 0 } nom && nom.Trim() is { Length: > 0 } net && net.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? net : null;
    }

    // ================================================================================================= LE RETOUR

    /// <summary>TraiterFichier : un flux par annonce publiee, ses PDF en pieces. Rend le refus (null : pris, ou deja recu). Tout ou rien.</summary>
    public static async Task<string?> RecevoirAsync(SqlConnection commune, ReglagesAnnoncesLegales reglages, string nom, byte[] contenu, string? origine, DateTime maintenant, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        if (await MessagesExtelia.DejaRecuAsync(commune, tx, CodeEdi, contenu, ct) is not null) return null;
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, CodeEdi, nom, "ZIP", contenu, EtatsFichierEntrant.Recu, maintenant, origine, null, null, ct);
        string? erreur = null, nomXml = null;
        byte[]? xml = null;
        await tx.SaveAsync("flux", ct);
        try
        {
            if (!Path.GetExtension(nom).Equals(".zip", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("L'extension du fichier entrant n'est pas '.zip'");
            using var zip = new ZipArchive(new MemoryStream(contenu), ZipArchiveMode.Read);
            var entree = zip.Entries.FirstOrDefault(e => Path.GetExtension(e.Name).Equals(".xml", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("Impossible de trouver un fichier XML dans le Zip : " + nom);
            (xml, nomXml) = (MessagesExtelia.Octets(entree), entree.Name);
            if (MessagesExtelia.Valider(xml, reglages.SchemaRetour) is { } invalide) throw new InvalidDataException($"Le retour de la publicité n'est pas conforme au schéma ({Path.GetFileName(reglages.SchemaRetour)}) : {invalide}");
            foreach (var retour in Charger(xml).Root!.Elements("listeRetourAvis"))
            {
                var avis = retour.Element("avisPublie")!;
                var identifiant = retour.Element("identifiantClient")!.Value;
                if (identifiant.Length < 4) throw new InvalidDataException($"L'identifiant d'annonce « {identifiant} » ne commence pas par un code greffe");
                using var ms = new MemoryStream();
                avis.Save(ms);
                var idFlux = await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, CodeEdi, identifiant[..4], "XML", ms.ToArray(), null, identifiant, maintenant, ct);
                foreach (var (champ, nature) in new[] { ("referenceFacture", "FACTJAL"), ("referencePublication", "JAL") })
                    if (avis.Element(champ)?.Value is { Length: > 0 } piece)
                        await FluxEntrants.AjouterPieceAsync(commune, tx, idFlux, piece, "PDF", nature,
                            zip.GetEntry(piece) is { } p ? MessagesExtelia.Octets(p) : throw new InvalidDataException($"Impossible de trouver dans le zip la pièce jointe entrante {piece}"), maintenant, ct);
            }
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or IOException)
        {
            await tx.RollbackAsync("flux", ct);
            erreur = e.Message;
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, maintenant, xml, nomXml, ct);
        await tx.CommitAsync(ct);
        return erreur;
    }

    private static XDocument Charger(byte[] octets) => XDocument.Load(new MemoryStream(octets));

    /// <summary>_Integration : la parution et la facture sur la publicite, les PDF au dossier numerique de l'affaire. Un retour recu deux fois est applique, et dit.</summary>
    public static async Task<BilanRpva> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, DistributeurNumeros numeros, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (integres, erreurs, aDire, retours) = (0, 0, new List<string>(), new List<RetourParution>());
        // Le meme PDF sert a plusieurs annonces : range une seule fois (_MiseEnVidiged, dicoGuidDocument).
        var ranges = new Dictionary<string, string>();
        foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, CodeEdi, greffe, ct))
        {
            ct.ThrowIfCancellationRequested();
            var le = maintenant();
            (int? publicite, string? erreur, string? dejaRecu, RetourParution? retour) = (null, null, null, null);
            var nouveaux = new Dictionary<string, string>();
            await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
            {
                try
                {
                    (publicite, dejaRecu, retour) = await AvisAsync(MessagesExtelia.Geste(baseGreffe, tx, le, numeros), flux, ranges, nouveaux, ct);
                    await tx.CommitAsync(ct);
                    foreach (var (cle, guid) in nouveaux) ranges[cle] = guid;
                }
                catch (Exception e) when (e is SqlException or InvalidOperationException or InvalidDataException or XmlException or FormatException)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    (publicite, erreur) = (null, e.Message);
                }
            }
            await FluxEntrants.FinirFluxAsync(commune, flux.Id, erreur is null ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration, publicite, flux.Reference, erreur, le, ct);
            if (erreur is null) { integres++; retours.Add(retour!); } else { erreurs++; aDire.Add($"{CodeEdi}, flux entrant {flux.Id} : {erreur}"); }
            if (dejaRecu is not null && erreur is null) aDire.Add(dejaRecu);
        }
        return new BilanRpva(integres, erreurs, aDire) { Retours = retours };
    }

    private static async Task<(int Publicite, string? Double, RetourParution Retour)> AvisAsync(GesteEnCours geste, FluxEntrantAIntegrer flux, Dictionary<string, string> ranges, Dictionary<string, string> nouveaux, CancellationToken ct)
    {
        var avis = Charger(flux.Flux ?? throw new InvalidDataException("Impossible de charger le xml du flux")).Element("avisPublie") ?? throw new InvalidDataException("Impossible de charger le xml du flux");
        string? V(string champ) => avis.Element(champ)?.Value;
        DateTime? D(string champ) => V(champ) is { } v ? DateTime.Parse(v, CultureInfo.InvariantCulture) : null;
        var identifiant = flux.Reference ?? "";
        int id;
        int? evenement;
        var anciennes = new Dictionary<string, object?>();
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) PBLCT_ID_PBLCT, PBLCT_ID_EVNPR, PBLCT_NUM_PARUTION, PBLCT_DATE_REALISATION, PBLCT_NUM_FACTURE, PBLCT_DATE_FACTURE, PBLCT_MONTANT_FACTURE, PBLCT_DEVISE_FACTURE,
                   ISNULL(PBLCT_DESTINATAIRE, '') AS Journal, (SELECT TOP (1) DTINS_LIBELLE FROM v2.DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_CODE = PBLCT_DESTINATAIRE) AS NomJournal
            FROM v2.PUBLICITE WITH (UPDLOCK) WHERE PBLCT_IDENTIFIANT_CLIENT = @i
            """, ct, new SqlParameter("@i", identifiant)))
        {
            if (identifiant.Length == 0 || !await r.ReadAsync(ct)) throw new InvalidOperationException($"La publicité avec l'id client {identifiant} est introuvable");
            (id, evenement) = (r.GetInt32(0), r[1] as int?);
            for (var i = 2; i < r.FieldCount; i++) anciennes[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        }
        var neuves = new Dictionary<string, object?> { ["PBLCT_NUM_PARUTION"] = V("numeroParution"), ["PBLCT_DATE_REALISATION"] = D("dateParution") };
        if (V("numeroFacture") is { } facture) neuves["PBLCT_NUM_FACTURE"] = facture;
        if (D("dateFacture") is { } dateFacture) neuves["PBLCT_DATE_FACTURE"] = dateFacture;
        if (V("montantFacture") is { } montant) neuves["PBLCT_MONTANT_FACTURE"] = double.Parse(montant, CultureInfo.InvariantCulture);
        if (V("deviseFacture") is { } devise) neuves["PBLCT_DEVISE_FACTURE"] = devise;
        var k = 0;
        var noms = neuves.Keys.ToDictionary(c => c, _ => $"@v{k++}");
        await geste.EcrireAsync($"UPDATE v2.PUBLICITE SET {string.Join(", ", noms.Select(n => $"{n.Key} = {n.Value}"))}, PBLCT_ETAT_PUBLICITE = @e WHERE PBLCT_ID_PBLCT = @id", ct,
            [new SqlParameter("@id", id), new SqlParameter("@e", EtatPublie), .. neuves.Select(n => new SqlParameter(noms[n.Key], n.Value switch { DateTime => SqlDbType.DateTime, double => SqlDbType.Float, _ => SqlDbType.NVarChar }) { Value = n.Value ?? DBNull.Value })]);

        if (flux.Pieces.Count > 0)
        {
            var (entite, idEntite, role, code) = await AffaireAsync(geste, id, evenement, ct);
            var dossier = "";
            await using (var r = await geste.LireAsync("SELECT TOP (1) CONVERT(varchar(36), VGIDX_GUID_DOSSIER) FROM v2.VIDIGED_INDEX WHERE VGIDX_GUID_DOSSIER IS NOT NULL ORDER BY VGIDX_ID_VGIDX DESC", ct))
                if (await r.ReadAsync(ct)) dossier = r.GetString(0);
            foreach (var piece in flux.Pieces)
            {
                var nature = piece.Reference ?? "JAL";
                var cle = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(piece.Contenu)) + piece.Nom;
                if (!ranges.TryGetValue(cle, out var guid) && !nouveaux.TryGetValue(cle, out guid))
                {
                    guid = Guid.NewGuid().ToString("D").ToUpperInvariant();
                    await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
                    {
                        ["GDRG_NUM_DOCUMENT"] = guid, ["GDRG_EXTENSION"] = "pdf", ["GDRG_FICHIER"] = piece.Contenu, ["GDRG_NOM_FICHIER"] = piece.Nom, ["GDRG_REFERENCE"] = nature,
                        ["GDRG_LOGIN_NT_ARCHIVAGE"] = MessagesExtelia.AgentEdi, ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
                    }, ct);
                    nouveaux[cle] = guid;
                }
                await geste.InsererAsync("v2.VIDIGED_INDEX", "VGIDX_ID_VGIDX", new Dictionary<string, object?>
                {
                    ["VGIDX_TYPE_ENTITE"] = entite, ["VGIDX_ID_ENTITE"] = idEntite, ["VGIDX_DATE_RECEPTION"] = geste.Maintenant, ["VGIDX_NATURE_DOC"] = nature,
                    ["VGIDX_LIBELLE"] = $"{role}-{nature}-{code}-{geste.Maintenant.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}", ["VGIDX_TYPE_DEPOSANT"] = "AUTRE", ["VGIDX_NOM_DEPOSANT"] = "EDI",
                    ["VGIDX_ETAT"] = "V", ["VGIDX_GUID_DOCUMENT"] = guid, ["VGIDX_GUID_DOSSIER"] = dossier.Length > 0 ? dossier : null, ["VGIDX_ID_PBLCT"] = id, ["VGIDX_NB_PAGES"] = Pages(piece.Contenu), ["VGIDX_EXTENSION"] = "pdf",
                }, ct);
            }
        }

        // ConstruireListeMessageDejaPublie : la procedure est aux caracteres 5 a 14 de l'identifiant.
        var (journal, nomJournal) = (((string)anciennes["Journal"]!).Trim(), anciennes["NomJournal"] as string);
        if (anciennes["PBLCT_NUM_PARUTION"] is not string { Length: > 0 }) return (id, null, new RetourParution(journal, nomJournal, null));
        static string Dire(object? v) => v switch { null => "", DateTime d => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), IFormattable f => f.ToString(null, CultureInfo.GetCultureInfo("fr-FR")), _ => v.ToString()! };
        var procedure = identifiant.Length >= 14 ? identifiant[4..14] : identifiant;
        var changes = neuves.Where(n => Dire(n.Value) != Dire(anciennes[n.Key])).Select(n => $"    - {LibelleCourriel(n.Key)} : ancienne valeur = '{Dire(anciennes[n.Key])}', nouvelle valeur : '{Dire(n.Value)}'\r\n").ToList();
        var double_ = $"Procédure {procedure}" + (changes.Count == 0 ? " :  toutes les données de parution sont identiques.\r\n" : $", liste des différences : \r\n{string.Concat(changes)}");
        var differences = neuves.Where(n => Dire(n.Value) != Dire(anciennes[n.Key])).Select(n => $"{Libelles[n.Key]} : « {Dire(anciennes[n.Key])} » devient « {Dire(n.Value)} »").ToList();
        return (id, $"Annonces légales : un retour de parution déjà reçu vient d'être intégré pour la procédure {procedure} ("
            + (differences.Count == 0 ? "toutes les données de parution sont identiques" : string.Join(" ; ", differences)) + "). Supprimez les preuves de parution et factures en double de son dossier numérique.",
            new RetourParution(journal, nomJournal, double_));
    }

    private static string LibelleCourriel(string colonne) => colonne == "PBLCT_DEVISE_FACTURE" ? "devise facture" : Libelles[colonne];

    private static readonly Dictionary<string, string> Libelles = new()
    {
        ["PBLCT_NUM_PARUTION"] = "numéro de parution", ["PBLCT_DATE_REALISATION"] = "date de parution", ["PBLCT_NUM_FACTURE"] = "numéro de facture",
        ["PBLCT_DATE_FACTURE"] = "date de facturation", ["PBLCT_MONTANT_FACTURE"] = "montant facturé", ["PBLCT_DEVISE_FACTURE"] = "devise",
    };

    /// <summary>_MiseVidigedIndex : l'affaire de l'evenement publie ; une annonce de suppression la tient de la publicite qui la remplace.</summary>
    private static async Task<(string Entite, int Id, string Role, string Code)> AffaireAsync(GesteEnCours geste, int publicite, int? evenement, CancellationToken ct)
    {
        const string sql = """
            SELECT e.IdInstance AS EVNPR_ID_INSTN, e.IdProcedure AS EVNPR_ID_PRCLL, e.IdPrevention AS EVNPR_ID_PREVE, e.IdMesure AS EVNPR_ID_MSINS, i.NumeroRole AS INSTN_NUM_ROLE, i.IdPrevention AS INSTN_ID_PREVE, p.NumeroProcedure AS PRCLL_NUM_PC, v.NumeroPrevention AS PREVE_NUM_PRV, m.NumeroMesure AS MSINS_NUM_MESURE, e.TypeEvenement AS EVNPR_CODE_EVE_PRO, s.Code
            FROM (SELECT @evenement AS Id, CONVERT(varchar(10), NULL) AS Code WHERE @evenement IS NOT NULL
                  UNION ALL SELECT * FROM (SELECT TOP (1) PBLCT_ID_EVNPR AS Id, ISNULL(PBLCT_CODE_EP_SUPPR, '') AS Code FROM v2.PUBLICITE WHERE @evenement IS NULL AND PBLCT_ID_PREC_JAL = @publicite) AS x) AS s
            JOIN pcol.Evenement AS e ON e.Id = s.Id
            LEFT JOIN pcol.Instance AS i ON i.Id = e.IdInstance LEFT JOIN pcol.ProcedureCollective AS p ON p.Id = e.IdProcedure
            LEFT JOIN pcol.Prevention AS v ON v.Id = e.IdPrevention LEFT JOIN pcol.Mesure AS m ON m.Id = e.IdMesure
            """;
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@evenement", SqlDbType.Int) { Value = (object?)evenement ?? DBNull.Value }, new SqlParameter("@publicite", publicite));
        if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Impossible de trouver un événement de procédure pour la publicité d'id {publicite} : ses pièces ne peuvent pas être classées");
        var code = r["Code"] is string supprime ? supprime + "(supprimé)" : r["EVNPR_CODE_EVE_PRO"] as string ?? "";
        // L'ordre d'EvenementProcedure.EntiteParente : instance, procedure, prevention, mesure.
        if (r["EVNPR_ID_INSTN"] is int instance) return (r["INSTN_ID_PREVE"] is int ? "INSTANCE_PREVENTION" : "INSTANCE", instance, r["INSTN_NUM_ROLE"] as string ?? "", code);
        if (r["EVNPR_ID_PRCLL"] is int procedure) return ("PROCEDURE_COLLECTIVE", procedure, r["PRCLL_NUM_PC"] as string ?? "", code);
        if (r["EVNPR_ID_PREVE"] is int prevention) return ("PREVENTION", prevention, r["PREVE_NUM_PRV"] as string ?? "", code);
        if (r["EVNPR_ID_MSINS"] is int mesure) return ("MESURE", mesure, r["MSINS_NUM_MESURE"] as string ?? "", code);
        throw new InvalidOperationException($"L'événement de la publicité d'id {publicite} n'est rattaché à aucune affaire : ses pièces ne peuvent pas être classées");
    }

    /// <summary>FichierDisque.GetFichierPDF : le nombre de pages, -1 pour un PDF illisible.</summary>
    private static int Pages(byte[] pdf)
    {
        try { using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf); return doc.NumberOfPages; }
        catch (Exception e) when (e is UglyToad.PdfPig.Core.PdfDocumentFormatException or UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException or InvalidOperationException or ArgumentException or FormatException or IndexOutOfRangeException or KeyNotFoundException or NotSupportedException or IOException) { return -1; }
    }
}

/// <summary>
/// LES ANNONCES LEGALES AU FIL DE LA JOURNEE. ETEINT PAR DEFAUT (« Echanges:AnnoncesLegales:Greffes » vide). A remplir pour l'allumer : Greffes,
/// DossierReception (les zips de retour des journaux), DossierSchemas (le dossier qui contient JAL\schema_*.xsd), VersionSchema (V02 par defaut).
/// </summary>
public sealed class EchangeAnnoncesLegales(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration,
                                           ILogger<EchangeAnnoncesLegales> log, Courriels.ServiceCourriels? courriels = null)
    : EchangeJudiciaire(catalogue, commune, numeros, journal, supervision, configuration, log, courriels)
{
    public const string NomTraitement = "echanges-annonces-legales";

    public override string Nom => NomTraitement;
    protected override string Section => "AnnoncesLegales";

    private ReglagesAnnoncesLegales Reglages() => new(Exige("DossierSchemas"), Reglage("VersionSchema") ?? "V02");

    /// <summary>Un retour peut porter des annonces de plusieurs greffes : le premier greffe actif le prend, chaque greffe integre les siennes.</summary>
    protected override bool EstDuGreffe(string nomFichier, string greffe) => true;

    protected override Task<bool> AIntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => FluxEntrants.FluxAIntegrerAsync(commune, AnnoncesLegales.CodeEdi, greffe, ct);
    protected override Task<bool> APreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => AnnoncesLegales.BordereauxDusAsync(commune, baseGreffe, greffe, ct);

    protected override Task<string?> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] contenu, string chemin, CancellationToken ct)
        => AnnoncesLegales.RecevoirAsync(commune, Reglages(), nom, contenu, chemin, DateTime.Now, ct);

    protected override async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var bilan = await AnnoncesLegales.IntegrerAsync(commune, baseGreffe, greffe, Numeros, () => DateTime.Now, ct);
        if (bilan.Integres > 0) Log.LogInformation("Annonces légales, greffe {Greffe} : {Integres} retours de parution intégrés", greffe, bilan.Integres);
        if (Reglage("CourrielExpediteur") is null) return bilan.ADire;
        var (nom, judiciaire) = await GreffeAsync(baseGreffe, ct);
        return [.. bilan.ADire, .. await EcrireAuxGreffesAsync(greffe, CourrielsEchanges.Retours(greffe, nom, bilan.Retours, Adresses(greffe).Greffe is not null, judiciaire), ct)];
    }

    protected override async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var fichiers = await AnnoncesLegales.PreparerAsync(commune, baseGreffe, greffe, Reglages(), DossierSortie, () => DateTime.Now, ct);
        foreach (var f in fichiers.Where(f => f.Chemin is not null)) Log.LogInformation("Annonces légales : {Nom} construit, déposé dans {Chemin}, non envoyé", f.Nom, f.Chemin);
        IReadOnlyList<string> rates = [];
        if (Reglage("CourrielExpediteur") is not null && fichiers.Any(f => f.Envoye is not null))
        {
            var (nom, _) = await GreffeAsync(baseGreffe, ct);
            rates = await EcrireAuxGreffesAsync(greffe, fichiers.Where(f => f.Envoye is not null).Select(f => CourrielsEchanges.Bordereau(nom, f.Envoye!, Adresses(greffe))).OfType<CourrielEchange>(), ct);
        }
        return [.. fichiers.Where(f => f.Erreur is not null).Select(f => f.Erreur!), .. rates];
    }

    /// <summary>Le nom du greffe en toutes lettres et l'adresse de son service judiciaire.</summary>
    private async Task<(string Nom, string? Judiciaire)> GreffeAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        var geste = MessagesExtelia.Geste(baseGreffe, tx, DateTime.Now, Numeros);
        var nom = await DepotsPcV2.GreffeNomAsync(geste, ct);
        await using var r = await geste.LireAsync("SELECT TOP (1) CourrielJudiciaire FROM ref.InformationGreffe ORDER BY Id", ct);
        return (nom, await r.ReadAsync(ct) ? r[0] as string : null);
    }
}

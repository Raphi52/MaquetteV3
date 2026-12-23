using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES GREFFES GAGI ET LE CENTRE D'IMPRESSION (lot 3 du plan-30d57fd7, 23/12/2026).
//
// Vingt greffes qui n'ont pas RIG (logiciel GAGI) confient leurs plis au centre d'impression d'Amitel. L'automate EDI de la V2 tient
// leurs echanges (Edi\DLL\EdiMetier\EdiPlieuse) :
//   - PLIEUSE (CmdPlieuseEdiEntrant.cs) : un ZIP « IMPEXT.<compte>.<greffe>.<date>.zip », un XML LotEnveloppes et ses PDF ; un flux par
//     enveloppe, puis une enveloppe IMP_ENVELOPPE et ses IMP_FICHIER au centre ;
//   - PLIEUSE_AR (CmdPlieuseAREdiSortant.cs) : l'accuse du ZIP, bon ou en erreur ;
//   - PLIEUSE_SUIVI (CmdPlieuseSuiviEdiSortant.ExtraireRigGagi) : pour chaque enveloppe suivie, son timbre, son poids et ses dates ;
//   - POSTE_STATUTS sortant (CmdPlieuseRetourLaPosteEdiSortant._ExtraireRigPourGagi) : les statuts de La Poste ;
//   - POSTE_PREUVE_DEPOT sortant (CmdPlieuseRetourLaPostePreuveDepotEtARSortant.cs) : chaque preuve ou accuse, avec son JSON.
// La V3 les refait a l'identique, fichiers compris (memes noms, memes XML : tests/EchangesCheck/LrarGagi.cs, contre le code V2 compile).
// Le centre est ici ECRIT (ses enveloppes, IENV_ETAT, SVE_IS_NEW) : EchangesGagi n'accepte donc que la base jetable de la plieuse locale,
// comme EnvoiLrar. Les fichiers vont dans edi.FichierSortant et un dossier local ; rien n'est transmis.
//
// ECARTS NOMMES : la date limite d'envoi et la priorite (CalcDateMaxEnvoi) sont du ressort du centre, qui les calcule a sa preparation ;
// le XML recu n'est pas confronte au XSD de \\ged2 (absent des sources) mais a la meme structure, lue champ par champ ; un AR en echec
// de construction est une erreur, la V2 l'avale (catch vide).
// ============================================================
public static class PlieuseGagi
{
    public const string Demandes = "PLIEUSE", Accuse = "PLIEUSE_AR", Suivi = "PLIEUSE_SUIVI", Statuts = RetoursLrar.CodeEdi, Preuves = RetoursLrar.CodePreuves;

    /// <summary>EDISOR_CFT_IDF des quatre EDI sortants (EDI_GREFFE_2025, EDI_SORTANT, lu le 23/12/2026) ; l'accuse n'en a pas.</summary>
    public const string Idf = "PLIEUSE";

    /// <summary>Un fichier construit : son nom et ses octets.</summary>
    public sealed record Fichier(int Id, string Nom, byte[] Contenu);

    // ------------------------------------------------------------------------------------------------- 1. RECEVOIR (PLIEUSE)

    /// <summary>TraiterFichier : le ZIP d'un greffe, decoupe en un flux par enveloppe avec ses PDF ; rend l'accuse construit et l'erreur (null : bon).</summary>
    public static async Task<(Fichier Accuse, int Enveloppes, string? Erreur)> RecevoirAsync(SqlConnection commune, string nom, byte[] zip, string? origine, DateTime maintenant, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, Demandes, nom, "ZIP", zip, EtatsFichierEntrant.Recu, maintenant, origine, null, null, ct);
        string? erreur = null, nomXml = null;
        byte[]? xmlt = null;
        var enveloppes = new List<XElement>();
        var fichiers = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            foreach (var e in archive.Entries.Where(e => e.Name.Length > 0)) fichiers[e.Name] = RetoursLrar.Octets(e);
            var xmls = fichiers.Keys.Where(n => n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
            if (xmls.Count > 1) throw new InvalidDataException($"On a {xmls.Count} xml");
            if (xmls.Count == 0) throw new InvalidDataException("On n'a pas de xml");
            nomXml = xmls[0];
            xmlt = fichiers[nomXml];
            enveloppes = Lot(xmlt);
            foreach (var env in enveloppes)
                foreach (var f in env.Elements("Fichiers"))
                    if (!fichiers.ContainsKey(Texte(f, "NomFichier"))) throw new InvalidDataException("Crash : fichier absent du zip : " + Texte(f, "NomFichier"));
        }
        catch (Exception e) when (e is InvalidDataException or XmlException) { erreur = e is XmlException ? "Erreur xml : " + e.Message : e.Message; }
        if (erreur is null)
            foreach (var env in enveloppes)
            {
                var adresse = env.Element("Adresse")!;
                var reference = new ParametresV2().Fixer("Id", Texte(env, "IdEnveloppe")).Fixer("adr1", Texte(adresse, "Ligne1")).Fixer("cp", Texte(adresse, "CodePostal"));
                var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, Demandes, Texte(env, "CodeExpediteur"), "XML", Utf8(env), null, reference.ToString(), maintenant, ct);
                foreach (var f in env.Elements("Fichiers"))
                {
                    var piece = new ParametresV2();
                    foreach (var champ in f.Elements()) piece.Fixer(champ.Name.LocalName, champ.Value);
                    await FluxEntrants.AjouterPieceAsync(commune, tx, flux, Texte(f, "NomFichier"), "PDF", piece.ToString(), fichiers[Texte(f, "NomFichier")], maintenant, ct);
                }
            }
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, maintenant, xmlt, nomXml, ct);

        // CmdPlieuseAREdiSortant.CreateFichierAR, toujours (finally) : le greffe est le 3e morceau du nom du ZIP, « 0000 » sinon.
        var m = Regex.Match(nom, @"([^\.]*)\.([^\.]*)\.([^\.]*)\..*$");
        var ar = new XElement("ArFichierEnveloppe", new XElement("VersionSchema", "1.0"), Champ("NomFichier", nom), new XElement("DatePriseEnCompte", Instant(maintenant)),
            new XElement("CodeErreur", erreur is null ? "0" : "1"), new XElement("NombreEnveloppe", erreur is null ? enveloppes.Count.ToString(CultureInfo.InvariantCulture) : "0"),
            erreur is null ? null : Champ("LibelleErreur", erreur));
        var nomAr = $"IMPEXTAR.{(m.Success ? m.Groups[3].Value : "0000")}.{Milliemes(maintenant)}.xml";
        var accuse = await EcrireFichierAsync(commune, tx, Accuse, null, nomAr + ".zip", Zip((nomAr, AvecBom(ar))), [], maintenant, ct);
        await tx.CommitAsync(ct);
        return (accuse, erreur is null ? enveloppes.Count : 0, erreur);
    }

    /// <summary>Le LotEnveloppes, relu et reecrit comme le serialiseur de la V2 (EnveloppeType.GetXml) : les champs connus, dans l'ordre du XSD.</summary>
    private static List<XElement> Lot(byte[] xml)
    {
        XElement racine;
        using (var m = new MemoryStream(xml)) racine = XElement.Load(m);
        if (racine.Name.LocalName != "LotEnveloppes") throw new InvalidDataException("Erreur xml : LotEnveloppes attendu, « " + racine.Name.LocalName + " » reçu");
        var lot = new List<XElement>();
        foreach (var e in racine.Elements("Enveloppes"))
        {
            string Exige(XElement de, string champ) => de.Element(champ)?.Value ?? throw new InvalidDataException($"Erreur xml : {champ} manque");
            string Entier(string v, string champ) => int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                ? n.ToString(CultureInfo.InvariantCulture) : throw new InvalidDataException($"Erreur xml : {champ} = « {v} »");
            string Oui(string v, string champ) => v.Trim() switch { "1" or "true" => "true", "0" or "false" => "false", _ => throw new InvalidDataException($"Erreur xml : {champ} = « {v} »") };
            var a = e.Element("Adresse") ?? throw new InvalidDataException("Erreur xml : Adresse manque");
            var fichiers = e.Elements("Fichiers").Select(f => new XElement("Fichiers", Champ("NomFichier", Exige(f, "NomFichier")),
                new XElement("NombreExemplaire", Entier(Exige(f, "NombreExemplaire"), "NombreExemplaire")), new XElement("RectoVerso", Oui(Exige(f, "RectoVerso"), "RectoVerso")),
                new XElement("Papier", Exige(f, "Papier").Trim() is "NORMAL" or "SECURISE" ? Exige(f, "Papier").Trim() : throw new InvalidDataException("Erreur xml : Papier inconnu")))).ToList();
            if (fichiers.Count == 0) throw new InvalidDataException("Erreur xml : Fichiers manque");
            lot.Add(new XElement("EnveloppeType", Champ("CodeExpediteur", Exige(e, "CodeExpediteur")), Champ("IdEnveloppe", Exige(e, "IdEnveloppe")), Champ("TypeCourrier", Exige(e, "TypeCourrier")),
                new XElement("TypeUrgence", Entier(Exige(e, "TypeUrgence"), "TypeUrgence")),
                e.Element("ModeEnvoi") is { } mode ? new XElement("ModeEnvoi", Entier(mode.Value, "ModeEnvoi")) : null,
                e.Element("CIPremium") is { } cip ? new XElement("CIPremium", Oui(cip.Value, "CIPremium")) : null,
                new XElement("Adresse", new[] { "NomDestinataire", "Ligne1", "Ligne2", "Ligne3", "CodePostal", "BureauDistributeur", "Pays", "Commune" }
                    .Where(c => a.Element(c) != null).Select(c => Champ(c, a.Element(c)!.Value))), fichiers));
        }
        return lot;
    }

    // ------------------------------------------------------------------------------------------------- 2. LES PLIS AU CENTRE

    /// <summary>IntegrerRig : chaque flux extrait devient une enveloppe du centre et ses fichiers ; un refus met le flux en erreur. Rend les plis crees et
    /// les erreurs. <paramref name="pays"/> : le nom d'un pays par son code Infogreffe (TableRef PAYS), null s'il est inconnu.</summary>
    public static async Task<(int Plis, IReadOnlyList<string> Erreurs)> IntegrerAsync(SqlConnection centre, SqlConnection commune, SqlConnection parametres, string greffe,
        Func<string, Task<string?>> pays, DateTime maintenant, CancellationToken ct)
    {
        var plis = 0;
        var erreurs = new List<string>();
        var sansPremium = await VraiAsync(parametres, "CI_PREMIUM_DESACTIVATION_GAGI", greffe, ct);
        foreach (var f in await FluxEntrants.AIntegrerAsync(commune, Demandes, greffe, ct))
        {
            try
            {
                var env = XElement.Parse(Encoding.UTF8.GetString(f.Flux ?? []));
                var adr = env.Element("Adresse")!;
                var mode = int.Parse(env.Element("ModeEnvoi")?.Value ?? "0", CultureInfo.InvariantCulture);
                if (mode is 1 or 2) throw new InvalidDataException("Non géré pour le moment mode envoi " + mode);
                var recommande = mode == 3;
                // BlocAdresse (:236-262) : les lignes, la commune si elle differe du bureau, le code postal et le bureau, le pays etranger.
                var bloc = Texte(adr, "Ligne1") + string.Concat(new[] { "Ligne2", "Ligne3" }.Select(l => Texte(adr, l)).Where(l => l.Length > 0).Select(l => "|" + l));
                if (Texte(adr, "Commune") is { Length: > 0 } commune1 && commune1 != Texte(adr, "BureauDistributeur")) bloc += "|" + commune1;
                bloc += "|" + Texte(adr, "CodePostal") + " " + Texte(adr, "BureauDistributeur");
                var nomPays = "FRANCE";
                if (Texte(adr, "Pays") is { Length: > 0 } code && code != "FR" && await pays(code) is { } etranger) { nomPays = etranger; bloc += " (" + etranger + ")"; }
                var destinataire = Texte(adr, "NomDestinataire");
                await using var tx = (SqlTransaction)await centre.BeginTransactionAsync(ct);
                await using var cmd = new SqlCommand("""
                    DECLARE @r int; EXEC @r = sys.sp_getapplock @Resource = 'IMPORT_PLIEUSE', @LockMode = 'Exclusive', @LockOwner = 'Transaction';
                    IF @r < 0 THROW 51003, 'Import plieuse non verrouillé', 1;
                    -- Le centre et la base commune n'ont pas la meme transaction : un pli deja cree par un passage interrompu est repris, pas double.
                    DECLARE @id int = (SELECT IENV_ID_IMP_ENVELOPPE FROM dbo.IMP_ENVELOPPE WHERE IENV_CODEGREFFE = @g AND IENV_BLOC_ADRESSE = @clef);
                    IF @id IS NOT NULL BEGIN SELECT @id, 1; RETURN; END
                    INSERT dbo.IMP_ENVELOPPE (IENV_CODEGREFFE, IENV_BLOC_ADRESSE, IENV_ADR_LIGNE1, IENV_ADR_CODE_POSTAL, IENV_ADR_COMMUNE, IENV_ADR_PAYS, IENV_BLOC_ADRESSE_ENV, IENV_PHASE,
                        IENV_ID_IMP_FILE_DIFFEREE, IENV_NOM_FILE_RIG, IENV_CODE_PROSS, IENV_NUM_DEMANDE, IENV_DATE_VALIDATION, IENV_TYPE_TIMBRE, IENV_CIP_REF_CLIENT, IENV_CIP_TYPE_ENVOI,
                        IENV_DELETED, IENV_DATE_CREATION, IENV_ETAT)
                    SELECT @g, @clef, @l1, @cp, @commune, @pays, @bloc, 'CREEE', IFIL_ID_IMP_FILE_DIFFEREE, 'GAGI', @type, @idEnv, @validation, @mode, @idEnv, @cip, 0, @le, 'M'
                    FROM dbo.IMP_FILE_DIFFEREE WHERE IFIL_NOM_FILE = 'Impression Amitel';
                    IF @@ROWCOUNT <> 1 THROW 51006, 'File « Impression Amitel » absente du centre', 1;
                    SET @id = CONVERT(int, SCOPE_IDENTITY());
                    UPDATE dbo.IMP_ENVELOPPE SET IENV_CODE_BARRE = 'E' + RIGHT('000000000' + CONVERT(varchar(10), @id), 10) WHERE IENV_ID_IMP_ENVELOPPE = @id;
                    SELECT @id, 0;
                    """, centre, tx);
                void P(string nom, object? v) => cmd.Parameters.AddWithValue(nom, v is string { Length: 0 } or null ? DBNull.Value : v);
                P("@g", greffe); P("@clef", $"{f.Id}#|{greffe}#|{bloc}"); P("@l1", Texte(adr, "Ligne1")); P("@cp", Texte(adr, "CodePostal")); P("@commune", Texte(adr, "Commune"));
                P("@pays", nomPays); P("@bloc", destinataire.Length == 0 ? bloc : destinataire + "|" + bloc); P("@type", Texte(env, "TypeCourrier")); P("@idEnv", Texte(env, "IdEnveloppe"));
                P("@validation", await CreeLeAsync(commune, f.Id, ct)); P("@mode", recommande ? "3" : "0"); P("@cip", Texte(env, "CIPremium") == "true" && !sansPremium ? "1" : "0"); P("@le", maintenant);
                int id;
                bool deja;
                await using (var r = await cmd.ExecuteReaderAsync(ct)) { await r.ReadAsync(ct); (id, deja) = (r.GetInt32(0), r.GetInt32(1) == 1); }
                var ordre = 1;
                if (!deja)
                    foreach (var fichier in env.Elements("Fichiers"))
                    {
                        var piece = f.Pieces.FirstOrDefault(p => p.Nom == Texte(fichier, "NomFichier")) ?? throw new InvalidDataException("Pièce absente : " + Texte(fichier, "NomFichier"));
                        await using var ajout = new SqlCommand("""
                            INSERT dbo.IMP_FICHIER (IFIC_ID_IMP_ENVELOPPE, IFIC_NUM_ORDRE, IFIC_CODE_GREFFE, IFIC_FICHIER_TYPE_FICHIER_RIG, IFIC_FICHIER_ID, IFIC_BAC_PAPIER, IFIC_NB_EXEMPLAIRE,
                                IFIC_RECTO_VERSO, IFIC_CODE_MODELE_DOC, IFIC_CODE_PROSS, IFIC_DATE_CREATION)
                            VALUES (@env, @ordre, @g, 'EdiPieceJointe', @piece, @papier, @nb, @rv, 'GAGI', @type, @le);
                            """, centre, tx);
                        ajout.Parameters.AddWithValue("@env", id);
                        ajout.Parameters.AddWithValue("@ordre", ordre++);
                        ajout.Parameters.AddWithValue("@le", maintenant);
                        // PIJOEN_PIECE_JOINTE est lue dans la base EDI (CodeGreffe de la piece) : la base commune de la V3.
                        ajout.Parameters.AddWithValue("@g", CodeBaseEdi);
                        ajout.Parameters.AddWithValue("@piece", piece.Id);
                        ajout.Parameters.AddWithValue("@papier", Texte(fichier, "Papier"));
                        ajout.Parameters.AddWithValue("@nb", int.Parse(Texte(fichier, "NombreExemplaire"), CultureInfo.InvariantCulture));
                        ajout.Parameters.AddWithValue("@rv", Texte(fichier, "RectoVerso") == "true");
                        ajout.Parameters.AddWithValue("@type", Texte(env, "TypeCourrier"));
                        await ajout.ExecuteNonQueryAsync(ct);
                    }
                await tx.CommitAsync(ct);
                await FluxEntrants.FinirFluxAsync(commune, f.Id, EtatsFluxEntrant.Integre, id, f.Reference, null, maintenant, ct);
                plis++;
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                await FluxEntrants.ModifierFluxAsync(commune, null, f.Id, EtatsFluxEntrant.ErreurIntegration, null, e.Message, ct);
                erreurs.Add($"flux {f.Id} : {e.Message}");
            }
        }
        return (plis, erreurs);
    }

    /// <summary>Le « greffe » des pieces GAGI au centre : celui de la base EDI (RigGreffe.CodeGreffeEdiGreffe de la V2).</summary>
    public const string CodeBaseEdi = "EDI";

    // ------------------------------------------------------------------------------------------------- 3. LE SUIVI (PLIEUSE_SUIVI)

    /// <summary>ExtraireRigGagi : un flux par enveloppe marquee « M » au centre, puis « E » (partie) ou « F » (affranchie). Rend les flux ecrits.</summary>
    public static async Task<int> SuivreAsync(SqlConnection centre, SqlConnection commune, SqlConnection parametres, string greffe, DateTime maintenant, CancellationToken ct)
    {
        var sansPremium = await VraiAsync(parametres, "CI_PREMIUM_DESACTIVATION_GAGI_SORTANT", greffe, ct);
        var suivies = await LignesAsync(centre, """
            SELECT IENV_ID_IMP_ENVELOPPE, IENV_NUM_DEMANDE, IENV_NB_PAGES, IENV_NB_FEUILLE, IENV_POIDS, IENV_DATE_IMPRESSION, IENV_DATAMATRIX_TIMBRE, IENV_CIP_DATE_HEURE_RETOUR_ANNONCE_DEPOT,
                   IENV_CIP_ERREUR_CODE_RETOUR_ANNONCE_DEPOT, IENV_CODE_BARRE, IENV_DATE_MAX_ENVOI, IENV_DATE_CREATION, IENV_DATE_AFFRANCHISSEMENT, IENV_PRIX_AFFRANCHISSEMENT, IENV_DATE_DISTRIBUTION
            FROM dbo.IMP_ENVELOPPE
            WHERE IENV_ETAT = 'M' AND IENV_CODEGREFFE = @g AND IENV_NB_FEUILLE IS NOT NULL AND (IENV_CIP_TYPE_ENVOI = '0' OR IENV_CIP_DATE_HEURE_RETOUR_ANNONCE_DEPOT IS NOT NULL)
            ORDER BY IENV_ID_IMP_ENVELOPPE
            """, ct, ("@g", greffe));
        var ecrits = 0;
        foreach (var e in suivies)
        {
            var id = (int)e[0]!;
            // L'enveloppe d'origine : le flux PLIEUSE qui l'a creee, ou celui de la premiere enveloppe du meme envoi quand le centre l'a refaite
            // (GetListeEnveloppesPrecedentesGAGI, V2 ae2c2f5fe). Sans lui, la V2 ne rend rien et l'enveloppe reste a « M ».
            var origine = await OrigineAsync(commune, id, greffe, ct);
            if (origine is null && (await LignesAsync(centre, """
                    SELECT TOP (1) a.IENV_ID_IMP_ENVELOPPE FROM dbo.IMP_ENVELOPPE AS e JOIN dbo.IMP_ENVELOPPE AS a ON a.IENV_NUM_DEMANDE = e.IENV_NUM_DEMANDE
                    WHERE e.IENV_ID_IMP_ENVELOPPE = @id AND UPPER(TRIM(e.IENV_NOM_FILE_RIG)) = 'GAGI' AND e.IENV_BLOC_ADRESSE_ENV <> ''
                      AND CHARINDEX(RIGHT(e.IENV_BLOC_ADRESSE_ENV, CHARINDEX('#', REVERSE('#' + e.IENV_BLOC_ADRESSE_ENV)) - 1), a.IENV_BLOC_ADRESSE) > 0
                    ORDER BY a.IENV_ID_IMP_ENVELOPPE
                    """, ct, ("@id", id))).FirstOrDefault()?[0] is int premiere && premiere != id)
                origine = await OrigineAsync(commune, premiere, greffe, ct);
            if (origine is null) continue;
            var impression = e[5] as DateTime?;
            var affranchie = e[12] as DateTime?;
            var traitement = new XElement("Traitement",
                Champ("DataMatrix", impression is null ? "" : DataMatrix(e[6], e[7], e[8], e[9], sansPremium)),
                new XElement("DateMaxTimbre", (e[10] as DateTime? ?? DateTime.MinValue).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                new XElement("NbPages", Nombre(e[2])), new XElement("NbFeuilles", Nombre(e[3])), new XElement("Poids", Nombre(e[4])),
                new XElement("DatePriseEnCompte", Instant(e[11] as DateTime? ?? DateTime.MinValue)),
                impression is { } i ? new XElement("DateImpression", Instant(i)) : null,
                affranchie is { } a ? new XElement("DateAffranchissement", Instant(a)) : null,
                affranchie is null ? null : new XElement("PrixAffranchissement", ((e[13] as decimal?) ?? 0m).ToString("0.####", CultureInfo.InvariantCulture)),
                e[14] is DateTime remise ? new XElement("DateDistribution", Instant(remise)) : null);
            var reponse = new XElement("ReponseEnveloppeType", Champ("CodeExpediteur", Texte(origine, "CodeExpediteur")), Champ("IdEnveloppeExpediteur", Texte(origine, "IdEnveloppe")),
                new XElement("CodeErreur", "0"), traitement);
            await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
            {
                await FluxSortants.EcrireAsync(commune, tx, Suivi, greffe, id, EtatsFluxSortant.Extrait, Utf8(reponse), "XML", Reference(id) + " " + e[1], null, maintenant, ct);
                await tx.CommitAsync(ct);
            }
            // Le flux d'abord : interrompu ici, le passage suivant reprend le meme flux (EcrireAsync), sans doublon.
            await ExecuterAsync(centre, "UPDATE dbo.IMP_ENVELOPPE SET IENV_ETAT = CASE WHEN IENV_DATE_AFFRANCHISSEMENT IS NULL THEN 'E' ELSE 'F' END WHERE IENV_ID_IMP_ENVELOPPE = @id", ct, ("@id", id));
            ecrits++;
        }
        return ecrits;
    }

    /// <summary>Le timbre rendu au greffe : celui de La Poste quand elle a accepte le depot, vide sinon ; hors CIP, le code-barres d'Amitel.</summary>
    private static string DataMatrix(object? timbre, object? retourDepot, object? erreurDepot, object? codeBarre, bool sansPremium)
        => string.IsNullOrEmpty(timbre as string) || sansPremium ? codeBarre as string ?? ""
            : retourDepot is DateTime && string.IsNullOrEmpty(erreurDepot as string) ? (string)timbre! : "";

    // ------------------------------------------------------------------------------------------------- 4. LES STATUTS DE LA POSTE

    /// <summary>_ExtraireRigPourGagi : les statuts nouveaux de chaque enveloppe en un flux, puis marques vus ; un remboursement est demande au centre.</summary>
    public static async Task<int> StatutsAsync(SqlConnection centre, SqlConnection commune, SqlConnection parametres, string greffe, DateTime maintenant, CancellationToken ct)
    {
        if (!await VraiAsync(parametres, "LA_POSTE_ACTIVER_GAGI", greffe, ct)) return 0;
        var sansPremium = await VraiAsync(parametres, "CI_PREMIUM_DESACTIVATION_GAGI_SORTANT", greffe, ct);
        // TraiterStatutsLettreSimple : les statuts des lettres simples sont vus sans etre transmis.
        await ExecuterAsync(centre, """
            UPDATE s SET SVE_IS_NEW = 0 FROM dbo.SUIVI_ENVELOPPE AS s JOIN dbo.IMP_ENVELOPPE AS e ON e.IENV_ID_IMP_ENVELOPPE = s.SVE_IENV_ID_IMP_ENVELOPPE
            WHERE s.SVE_IS_NEW = 1 AND e.IENV_TYPE_TIMBRE = '0' AND e.IENV_DELETED = 0 AND e.IENV_CODEGREFFE = @g
            """, ct, ("@g", greffe));
        var nouveaux = await LignesAsync(centre, """
            SELECT s.SVE_ID_SUIVI_ENVELOPPE, e.IENV_ID_IMP_ENVELOPPE, e.IENV_NUM_DEMANDE, s.SVE_CODE_STATUT, s.SVE_DATE_HEURE_CHANGEMENT_STATUT, s.SVE_DATE_DEPOT, s.SVE_SITE_CHANGEMENT_STATUT,
                   s.SVE_DATE_HEURE_ENREGISTREMENT_AMITEL, e.IENV_DATE_IMPRESSION, e.IENV_DATAMATRIX_TIMBRE, e.IENV_CIP_DATE_HEURE_RETOUR_ANNONCE_DEPOT, e.IENV_CIP_ERREUR_CODE_RETOUR_ANNONCE_DEPOT,
                   e.IENV_CODE_BARRE, e.IENV_CIP_ID_PLI
            FROM dbo.SUIVI_ENVELOPPE AS s JOIN dbo.IMP_ENVELOPPE AS e ON e.IENV_ID_IMP_ENVELOPPE = s.SVE_IENV_ID_IMP_ENVELOPPE
            WHERE s.SVE_IS_NEW = 1 AND e.IENV_CODEGREFFE = @g
              AND (e.IENV_DELETED = 0 OR s.SVE_CODE_STATUT IN ('AMISUI_SUPPRESSION_PLI_STANDARD_CIP', 'AMISUI_SUPPRESSION_PLI_LR_CIP'))
            ORDER BY e.IENV_ID_IMP_ENVELOPPE, s.SVE_ID_SUIVI_ENVELOPPE DESC
            """, ct, ("@g", greffe));
        var ecrits = 0;
        foreach (var pli in nouveaux.GroupBy(s => (int)s[1]!))
        {
            var statuts = pli.ToList();
            var s0 = statuts[0];
            var origine = await OrigineAsync(commune, pli.Key, greffe, ct);
            // Une enveloppe supprimee avant d'etre rattachee n'a plus de flux : seule sa suppression part, sous son numero.
            if (origine is null && !(statuts.Count == 1 && ((string)s0[3]!).StartsWith("AMISUI_SUPPRESSION", StringComparison.OrdinalIgnoreCase))) continue;
            var dataMatrix = origine is null || s0[8] is not DateTime ? "" : DataMatrix(s0[9], s0[10], s0[11], s0[12], sansPremium);
            // CpiIdPli : pose seulement avec le timbre accepte par La Poste (:486-487) ; vide pour une suppression sans origine.
            string? cip = origine is null ? "" : dataMatrix.Length > 0 && !string.IsNullOrEmpty(s0[9] as string) && !sansPremium ? (s0[13] as string)?.TrimEnd() ?? "" : null;
            var reponse = new XElement("ReponseSuiviEnveloppeType", Champ("CodeExpediteur", origine is null ? greffe : Texte(origine, "CodeExpediteur")),
                Champ("IdEnveloppeExpediteur", origine is null ? s0[2] as string ?? "" : Texte(origine, "IdEnveloppe")),
                statuts.Select(s => new XElement("TraitementSuiviEnveloppe",
                    s[4] is DateTime le ? new XElement("DateChangementStatut", Instant(le)) : null, Champ("CodeStatut", (string)s[3]!),
                    s[5] is DateTime depot ? new XElement("DateDepot", depot.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null, Champ("SiteChangementStatut", s[6] as string ?? ""),
                    s[7] is DateTime enregistre ? new XElement("DateEnregistrementAmitel", Instant(enregistre)) : null)),
                Champ("DataMatrix", dataMatrix), cip is null ? null : Champ("CpiIdPli", cip));
            await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
            {
                await FluxSortants.EcrireAsync(commune, tx, Statuts, greffe, (int)s0[0]!, EtatsFluxSortant.Extrait, Utf8(reponse), "XML", $"GAGI {Reference(pli.Key)} {s0[2]}", null, maintenant, ct);
                await tx.CommitAsync(ct);
            }
            foreach (var s in statuts)
                await ExecuterAsync(centre, """
                    UPDATE dbo.SUIVI_ENVELOPPE SET SVE_IS_NEW = 0 WHERE SVE_ID_SUIVI_ENVELOPPE = @id;
                    IF @code = 'AMIREC_LR_PLI_A_REMBOURSER' AND NOT EXISTS (SELECT 1 FROM dbo.REMBOURSEMENT_ENVELOPPE WHERE RMB_ID_IMP_ENVELOPPE = @e)
                        INSERT dbo.REMBOURSEMENT_ENVELOPPE (RMB_CODEGREFFE, RMB_ID_IMP_ENVELOPPE, RMB_DATE_REMBOURSEMENT_LA_POSTE) VALUES (@g, @e, @le);
                    """, ct, ("@id", s[0]), ("@code", s[3]), ("@e", pli.Key), ("@g", greffe), ("@le", s[4]));
            ecrits++;
        }
        return ecrits;
    }

    // ------------------------------------------------------------------------------------------------- 5. LES PREUVES ET ACCUSES

    /// <summary>_CreerFichierSortantPourFluxGAGI : la piece d'un ZIP de La Poste, gardee pour le greffe GAGI dans la transaction de sa reception.
    /// Une enveloppe supprimee ou de developpement est refusee.</summary>
    public static async Task GarderPreuveAsync(SqlConnection centre, SqlConnection commune, SqlTransaction tx, RetoursLrar.PieceGagi p, DateTime maintenant, CancellationToken ct)
    {
        var e = (await LignesAsync(centre, "SELECT IENV_DELETED, IENV_NUM_DEMANDE FROM dbo.IMP_ENVELOPPE WHERE IENV_ID_IMP_ENVELOPPE = @id", ct, ("@id", p.Enveloppe))).Single();
        if (e[0] is true || p.Greffe.StartsWith("99", StringComparison.Ordinal)) throw new InvalidDataException("Enveloppe supprimée ou test de Dev. Non autorisé, ignoré");
        // CreateFluxSortant (FluxSortant.cs:45-65) reprend le flux du pli pas encore parti et efface ses pieces : preuve et accuse recus avant
        // tout depart, la V2 perdrait le premier. La V3 garde un flux par piece.
        await using var cmd = new SqlCommand("""
            INSERT INTO edi.FluxSortant (CodeEdi, CodeGreffe, Etat, Flux, Type, RigId, Reference, CreeLe) VALUES (@edi, @g, @etat, @json, 'TXT', @id, @ref, @le);
            INSERT INTO edi.PieceJointeSortant (IdFlux, Nom, Type, Contenu, CreeLe) VALUES (SCOPE_IDENTITY(), @nom, 'PDF', @pdf, @le);
            """, commune, tx);
        cmd.Parameters.AddWithValue("@edi", Preuves);
        cmd.Parameters.AddWithValue("@g", p.Greffe);
        cmd.Parameters.AddWithValue("@etat", EtatsFluxSortant.Extrait);
        cmd.Parameters.Add("@json", SqlDbType.VarBinary, -1).Value = p.Json;
        cmd.Parameters.AddWithValue("@id", p.Enveloppe);
        cmd.Parameters.AddWithValue("@ref", $"GAGI {p.Reference} {Reference(p.Enveloppe)} {e[1]}");
        cmd.Parameters.AddWithValue("@nom", p.Nom);
        cmd.Parameters.Add("@pdf", SqlDbType.VarBinary, -1).Value = p.Pdf;
        cmd.Parameters.Add("@le", SqlDbType.DateTime2).Value = maintenant;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ------------------------------------------------------------------------------------------------- 6. LES FICHIERS VERS LES GREFFES

    /// <summary>ConstruireFichier des trois EDI sortants d'un greffe : un lot pour le suivi, un lot pour les statuts, un ZIP par preuve.</summary>
    public static async Task<IReadOnlyList<Fichier>> ConstruireAsync(SqlConnection commune, string greffe, DateTime maintenant, CancellationToken ct)
    {
        var construits = new List<Fichier>();
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        var suivi = await FluxSortants.AReunirAsync(commune, tx, Suivi, [greffe], ct);
        if (suivi.Count > 0)
        {
            var nom = $"IMPEXTRET.{greffe}.{Milliemes(maintenant)}.xml";
            construits.Add(await EcrireFichierAsync(commune, tx, Suivi, Idf, nom + ".zip", Zip((nom, AvecBom(LotDe("LotReponsesEnveloppes", "ReponseEnveloppe", suivi)))), [.. suivi.Select(f => f.Id)], maintenant, ct));
        }
        var statuts = await FluxSortants.AReunirAsync(commune, tx, Statuts, [greffe], ct);
        if (statuts.Count > 0)
        {
            var nom = $"IMPEXTRET_{greffe}_LaPoste_{statuts[0].RigId}_{maintenant.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture)}";
            construits.Add(await EcrireFichierAsync(commune, tx, Statuts, Idf, nom + ".zip", Zip((nom + ".xml", AvecBom(LotDe("LotReponseSuiviEnveloppe", "ReponseSuiviEnveloppe", statuts)))), [.. statuts.Select(f => f.Id)], maintenant, ct));
        }
        foreach (var flux in await FluxSortants.AReunirAsync(commune, tx, Preuves, [greffe], ct))
        {
            var piece = (await LignesAsync(commune, "SELECT Nom, Contenu FROM edi.PieceJointeSortant WHERE IdFlux = @id ORDER BY Id", ct, tx, ("@id", flux.Id))).Single();
            var nom = Path.GetFileNameWithoutExtension((string)piece[0]!);
            // _RenommerAncienFichierSortantAvecNom : un nom deja parti s'efface devant le nouveau.
            await ExecuterAsync(commune, "UPDATE edi.FichierSortant SET Nom = LEFT(Nom + '_old.zip', 128) WHERE CodeEdi = @edi AND Nom = @nom", ct, tx, ("@edi", Preuves), ("@nom", nom + ".zip"));
            var json = Encoding.UTF8.GetPreamble().Concat(flux.Flux).ToArray();
            construits.Add(await EcrireFichierAsync(commune, tx, Preuves, Idf, nom + ".zip", Zip((nom + ".json", json), ((string)piece[0]!, (byte[])piece[1]!)), [flux.Id], maintenant, ct));
        }
        await tx.CommitAsync(ct);
        return construits;
    }

    private static XElement LotDe(string racine, string element, IReadOnlyList<FluxAReunir> flux)
        => new(racine, new XElement("VersionSchema", "1.0"), flux.Select(f => { var x = XElement.Parse(Encoding.UTF8.GetString(f.Flux)); return new XElement(element, x.Elements()); }));

    private static async Task<Fichier> EcrireFichierAsync(SqlConnection commune, SqlTransaction tx, string edi, string? idf, string nom, byte[] zip, int[] flux, DateTime maintenant, CancellationToken ct)
    {
        var id = await FluxSortants.InscrireFichierAsync(commune, tx, edi, "ZIP", idf, maintenant, ct);
        await FluxSortants.FinirFichierAsync(commune, tx, id, nom, zip, null, flux, maintenant, ct);
        return new(id, nom, zip);
    }

    // ------------------------------------------------------------------------------------------------- OUTILS

    private static string Reference(int enveloppe) => "E" + enveloppe.ToString("D10", CultureInfo.InvariantCulture);
    private static string Texte(XElement de, string champ) => de.Element(champ)?.Value ?? "";
    private static string Nombre(object? v) => Convert.ToInt32(v ?? -1, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);   // DBInt nul = -1
    private static string Instant(DateTime d) => XmlConvert.ToString(DateTime.SpecifyKind(d, DateTimeKind.Unspecified), XmlDateTimeSerializationMode.RoundtripKind);
    private static string Milliemes(DateTime d) => d.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
    /// <summary>Un texte vide se ferme sur lui-meme (« &lt;DataMatrix /&gt; »), comme le serialiseur de la V2.</summary>
    private static XElement Champ(string nom, string valeur) => valeur.Length == 0 ? new XElement(nom) : new XElement(nom, valeur);

    /// <summary>AmiSerialisation.SerializeObjetToString(objet, true, true, true) : UTF-8 sans BOM, indente, xsd puis xsi sur la racine.</summary>
    internal static byte[] Utf8(XElement racine)
    {
        var document = new XElement(racine.Name, new XAttribute(XNamespace.Xmlns + "xsd", "http://www.w3.org/2001/XMLSchema"),
            new XAttribute(XNamespace.Xmlns + "xsi", "http://www.w3.org/2001/XMLSchema-instance"), racine.Nodes());
        using var m = new MemoryStream();
        using (var w = XmlWriter.Create(m, new XmlWriterSettings { Indent = true, NewLineChars = "\r\n", Encoding = new UTF8Encoding(false) })) document.Save(w);
        return m.ToArray();
    }

    private static byte[] AvecBom(XElement racine) => [.. Encoding.UTF8.GetPreamble(), .. Utf8(racine)];

    private static byte[] Zip(params (string Nom, byte[] Contenu)[] entrees)
    {
        using var m = new MemoryStream();
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (nom, contenu) in entrees)
            {
                using var s = zip.CreateEntry(nom, CompressionLevel.Optimal).Open();
                s.Write(contenu);
            }
        return m.ToArray();
    }

    private static async Task<XElement?> OrigineAsync(SqlConnection commune, int enveloppe, string greffe, CancellationToken ct)
        => (await LignesAsync(commune, "SELECT TOP (1) Flux FROM edi.FluxEntrant WHERE RigId = @id AND CodeEdi = 'PLIEUSE' AND CodeGreffe = @g ORDER BY Id", ct, ("@id", enveloppe), ("@g", greffe)))
            .FirstOrDefault()?[0] is byte[] flux ? XElement.Parse(Encoding.UTF8.GetString(flux)) : null;

    private static async Task<DateTime> CreeLeAsync(SqlConnection commune, int flux, CancellationToken ct)
        => (DateTime)(await LignesAsync(commune, "SELECT CreeLe FROM edi.FluxEntrant WHERE Id = @id", ct, ("@id", flux))).Single()[0]!;

    private static async Task<bool> VraiAsync(SqlConnection parametres, string nom, string greffe, CancellationToken ct)
        => (await LignesAsync(parametres, "SELECT " + Plieuse.Reglage(nom, "PARAM_VALEUR_BOOL"), ct, ("@g", greffe))).Single()[0] is true;

    private static Task<List<object?[]>> LignesAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] p) => LignesAsync(cn, sql, ct, null, p);

    private static async Task<List<object?[]>> LignesAsync(SqlConnection cn, string sql, CancellationToken ct, SqlTransaction? tx, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lignes = new List<object?[]>();
        while (await r.ReadAsync(ct))
        {
            var valeurs = new object[r.FieldCount];
            r.GetValues(valeurs);
            lignes.Add([.. valeurs.Select(v => v is DBNull ? null : v)]);
        }
        return lignes;
    }

    private static Task ExecuterAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] p) => ExecuterAsync(cn, sql, ct, null, p);

    private static async Task ExecuterAsync(SqlConnection cn, string sql, CancellationToken ct, SqlTransaction? tx, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

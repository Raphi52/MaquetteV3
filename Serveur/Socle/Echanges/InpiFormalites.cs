using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Guichet unique, à partir du ZIP local de EdiInpiFormalite.CreateZipFile.
/// Aucune récupération, aucun acquittement. Une modification RCS est une nouvelle demande.
/// Seule la régularisation AMENDED reprend le dossier d'une demande déjà reçue.</summary>
public static class InpiFormalites
{
    public const string Code = "INPI_FORMA", Maj = "INPI_FORMA_MAJ", CleGreffes = "Echanges:InpiFormalites:Greffes";
    private const string Technique = "formalite_inpi.xml", Fonctionnel = "formality.xml", Liasse = "liasse_norme_fonctionnelle.xml",
        Catalogue = DematComptesAnnuels.FichierPieces, Be = "beneficiaires_effectifs.xml", Json = "formalite_inpi_nf_JSon_Complet.json";

    // Inpi.GetFilenameFicent et _GetFormalitesSansDoublon : à numéro national identique le plus petit id prime.
    public static IEnumerable<string> Attente(string dossier, string greffe)
    {
        foreach (var code in new[] { Code, Maj })
        {
            var chemin = Path.Combine(dossier, code);
            if (!Directory.Exists(chemin)) continue;
            foreach (var fichier in Directory.EnumerateFiles(chemin, greffe + "_*.zip")
                .OrderBy(f => int.TryParse(Path.GetFileNameWithoutExtension(f).Split('_')[^1], out var id) ? id : int.MaxValue))
                yield return fichier;
        }
    }

    public static async Task<bool> EnAttenteAsync(SqlConnection cn, string greffe, CancellationToken ct)
        => await FluxEntrants.FluxAIntegrerAsync(cn, Code, greffe, ct) || await FluxEntrants.FluxAIntegrerAsync(cn, Maj, greffe, ct);

    private sealed record Message(string Id, string Numero, string Liaison, string Nature, string Personne, string Designation,
        XElement Forme, XElement Service, XElement References, string? Siren, string? Juridique, string Emetteur, ParametresV2 Reference);

    private static XElement Xml(byte[] contenu, string racine)
    {
        using var lecteur = XmlReader.Create(new MemoryStream(contenu), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var element = XElement.Load(lecteur);
        return element.Name == racine ? element : throw new InvalidDataException($"Racine XML attendue : {racine}.");
    }

    private static string Requis(XElement? parent, string champ)
        => parent?.Element(champ)?.Value.Trim() is { Length: > 0 } v ? v : throw new InvalidDataException($"Champ obligatoire absent : {champ}.");

    private static int Identifiant(XElement element)
        => int.TryParse(Requis(element, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
            ? id : throw new InvalidDataException("Identifiant INPI invalide.");

    // InpiFormaEdiEntrant, InpiFormaMajEdiEntrant et EdiInpiFormalite.cs:405-450, 769-919.
    private static Message Lire(string greffe, string code, byte[] technique, byte[] fonctionnel, byte[] regent)
    {
        var demande = Xml(technique, "FormaliteInpi");
        var resume = demande.Element("formality");
        var forme = Xml(fonctionnel, "Formality");
        var racine = Xml(regent, "REGENT-XML");
        var liasse = racine.Element("ServiceApplicatif")?.Element("Liasse");
        var service = liasse?.Element("Service") ?? throw new InvalidDataException("Service de la liasse absent.");
        var liaison = Requis(service.Element("IDF"), "C02");
        var id = Identifiant(demande).ToString(CultureInfo.InvariantCulture);
        var national = Requis(forme, "numNat");
        var nature = Requis(forme, "typeFormalite");
        var personne = Requis(forme, "typePersonne");
        if (Requis(demande, "status") != (code == Maj ? "AMENDED" : "VALIDATION_PENDING"))
            throw new InvalidDataException("Statut de la demande incompatible avec le circuit INPI.");
        if (Requis(racine, "Destinataire") != "G" + greffe ||
            demande.Element("partnerCenter")?.Element("code")?.Value is { Length: > 0 } centre && centre != "G" + greffe)
            throw new InvalidDataException("Mauvaise destination de la formalité INPI.");
        if (Requis(racine, "VersionNorme") != "V2016.02" || !Requis(racine, "Emetteur").StartsWith('J'))
            throw new InvalidDataException("Liasse hors du circuit du guichet unique.");
        if (Requis(forme, "liasseNumber") != liaison || Requis(resume, "liasseNumber") != liaison ||
            Requis(resume, "numNat") != national || Requis(resume, "typeFormalite") != nature ||
            Requis(resume, "typePersonne") != personne || Identifiant(resume!) != Identifiant(forme))
            throw new InvalidDataException("Identifiants ou nature incohérents entre les XML de la formalité.");
        if (nature is not ("C" or "M") || personne is not ("M" or "P"))
            throw new InvalidDataException("Type de formalité non pris en charge (création ou modification attendue).");
        var refs = forme.Element("references") ?? throw new InvalidDataException("Nœud references absent.");
        var siren = Requis(refs, "siren");
        Requis(refs, "nicSiege");
        if (Requis(refs, "nafSiege") != "0000Z")
        {
            Requis(refs, "nicEtablissementPrincipal");
            Requis(refs, "nafEtablissementPrincipal");
        }
        var entreprise = liasse!.Element("Entreprise")?.Element("IPU")?.Element("U02")?.Value;
        if (siren.Length != 9 || !siren.All(char.IsAsciiDigit) || (!string.IsNullOrEmpty(entreprise) && entreprise != siren))
            throw new InvalidDataException("SIREN invalide ou différent de celui de la liasse.");
        if (nature == "M" && string.IsNullOrEmpty(entreprise)) throw new InvalidDataException("SIREN de la modification absent.");
        var pm = liasse.Element("PersonneMorale");
        var pp = liasse.Element("PersonnePhysique")?.Element("ICP")?.Element("P01");
        var designation = personne == "M" ? Requis(pm?.Element("ICM")?.Element("M01"), "M01.1")
            : Requis(pp, "P01.3") + " " + Requis(pp, "P01.2");
        var deno = resume!.Element("companyName")?.Value;
        var reference = new ParametresV2().Fixer("IdRequest", id).Fixer("NumLiasse", liaison).Fixer("TypeFormalite", nature)
            .Fixer("TypePersonne", personne == "M" ? "PM" : "PP")
            .Fixer("Deno", string.IsNullOrEmpty(deno) ? resume.Element("referenceMandataire")?.Value : deno).Fixer("NumNational", national);
        return new(id, national, liaison, nature, personne, designation, forme, service, refs, entreprise,
            pm?.Element("FJM")?.Element("M21")?.Element("M21.1")?.Value, Requis(racine, "Emetteur"), reference);
    }

    private static byte[] Extraire(ZipArchive zip, string nom)
    {
        var entree = zip.GetEntry(nom) ?? throw new InvalidDataException($"Fichier manquant : {nom}.");
        using var source = entree.Open();
        using var copie = new MemoryStream();
        source.CopyTo(copie);
        if (copie.Length == 0 || copie.Length != entree.Length) throw new InvalidDataException("Fichier vide ou tronqué.");
        return copie.ToArray();
    }

    private static void VerifierPdf(byte[] contenu)
    {
        try
        {
            using var pdf = PdfReader.Open(new MemoryStream(contenu), PdfDocumentOpenMode.Import);
            if (pdf.PageCount == 0) throw new InvalidDataException("PDF sans page.");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            throw new InvalidDataException("Pièce PDF illisible.", e);
        }
    }

    private static (Message Message, byte[] Flux, List<PieceEntrante> Pieces) Ouvrir(string nom, string greffe, string code, byte[] contenu)
    {
        using var zip = new ZipArchive(new MemoryStream(contenu), ZipArchiveMode.Read);
        long total = 0;
        var noms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in zip.Entries)
        {
            if (!noms.Add(e.FullName)) throw new InvalidDataException("Nom de pièce en double dans le ZIP.");
            if (e.Length > Array.MaxLength - total) throw new InvalidDataException("Archive trop grande pour une réception en mémoire.");
            total += e.Length;
        }
        var pieces = new List<PieceEntrante>();
        byte[] Ajouter(string fichier, string type, string? reference)
        {
            var octets = Extraire(zip, fichier);
            pieces.Add(new(0, fichier, type, reference, octets));
            return octets;
        }
        var flux = Extraire(zip, Liasse);
        var message = Lire(greffe, code, Ajouter(Technique, "XML", "XML-TECHNIQUE"), Ajouter(Fonctionnel, "XML", "XML-FONCTIONNEL"), flux);
        if (nom != greffe + (code == Maj ? "_MAJ_" : "_") + message.Id + ".zip")
            throw new InvalidDataException("Destination ou identifiant du nom de fichier incorrect.");
        if (zip.GetEntry(Json) is not null)
        {
            using var document = JsonDocument.Parse(Texte(Ajouter(Json, "TXT", null)));
        }
        var be = zip.GetEntry(Be) is not null;
        if (be) Xml(Ajouter(Be, "XML", "XML-COMPLEMENTAIRE"), "ArrayOfBeneficiairesEffectifs");
        message.Reference.Fixer("BE", be ? "Oui" : "Non");
        var meta = Ajouter(Catalogue, "XML", "XML-METADATA");
        Xml(meta, "ArrayOfAttachment");
        var documents = PieceInpi.Lire(meta);
        foreach (var type in new[] { "PJ_99", "PJ_95" })
            if (!documents.Any(d => d.TypeDocument == type)) throw new InvalidDataException($"Pièce obligatoire absente : {type}.");
        var ids = new HashSet<int>();
        foreach (var d in documents)
        {
            var fichier = $"{d.Id}-{d.NomDocument}";
            if (d.Id <= 0 || !ids.Add(d.Id) || string.IsNullOrWhiteSpace(d.TypeDocument) || string.IsNullOrWhiteSpace(d.NomDocument)
                || fichier.Length > 128 || fichier.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || fichier.Contains('\\') || fichier.Contains('/')
                || fichier.Contains(':') || fichier.EndsWith('.') || fichier.EndsWith(' '))
                throw new InvalidDataException("Nom ou identifiant de pièce invalide ou en double.");
            if (!string.Equals(d.Extension, "pdf", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Pièce hors format PDF.");
            if (zip.GetEntry(fichier) is null) throw new InvalidDataException($"Pièce annoncée manquante (id {d.Id}).");
            VerifierPdf(Ajouter(fichier, "PDF", d.TypeDocument));
        }
        return (message, flux, pieces);
    }

    private static string Texte(byte[] contenu) => Encoding.UTF8.GetString(contenu).TrimStart('\uFEFF');

    public static async Task<BilanReceptionDemat> RecevoirAsync(SqlConnection cn, string greffe, string code, string nom,
        byte[] zip, string? origine, CancellationToken ct)
    {
        if (code is not (Code or Maj)) throw new ArgumentOutOfRangeException(nameof(code));
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        // Une erreur d'intégration autorise la présentation corrigée sous le même nom.
        await using var controle = new SqlCommand("""
            SELECT TOP (1) 1 FROM edi.FichierEntrant f WITH (UPDLOCK,HOLDLOCK)
            JOIN edi.FluxEntrant e ON e.IdFichier=f.Id
            WHERE f.CodeEdi=@code AND f.Nom=@nom AND e.CodeGreffe=@greffe AND e.Etat IN (1,2)
              AND (@code='INPI_FORMA' OR f.Contenu=@zip)
            """, cn, tx);
        controle.Parameters.AddWithValue("@code", code);
        controle.Parameters.AddWithValue("@nom", nom);
        controle.Parameters.AddWithValue("@greffe", greffe);
        controle.Parameters.Add("@zip", SqlDbType.VarBinary, -1).Value = zip;
        if (await controle.ExecuteScalarAsync(ct) is not null) return new(nom, null, 0, "Fichier INPI déjà reçu.");
        var id = await FluxEntrants.InscrireFichierAsync(cn, tx, code, nom, "ZIP", zip, EtatsFichierEntrant.Recu, DateTime.Now, origine, null, null, ct);
        try
        {
            var (message, flux, pieces) = Ouvrir(nom, greffe, code, zip);
            var idFlux = await FluxEntrants.AjouterFluxAsync(cn, tx, id, code, greffe, "XML", flux, null, message.Reference.ToString(), DateTime.Now, ct);
            foreach (var p in pieces)
                await FluxEntrants.AjouterPieceAsync(cn, tx, idFlux, p.Nom, p.Type, p.Reference, p.Contenu, DateTime.Now, ct);
            await FluxEntrants.FinirFichierAsync(cn, tx, id, EtatsFichierEntrant.Traite, null, DateTime.Now, pieces[0].Contenu, Technique, ct);
            await tx.CommitAsync(ct);
            return new(nom, id, 1, null);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or JsonException)
        {
            var motif = e is InvalidDataException ? e.Message : "XML ou JSON illisible.";
            await FluxEntrants.FinirFichierAsync(cn, tx, id, EtatsFichierEntrant.ErreurTraitement, motif, DateTime.Now, null, null, ct);
            await tx.CommitAsync(ct);
            return new(nom, null, 0, motif);
        }
    }

    private sealed record Demande(int Id, int Affaire, int Liasse, string Numero, string Processus, string Nom, string Etat);

    public static async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection greffe, string codeGreffe,
        string dossierPieces, DistributeurNumeros numeros, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var code in new[] { Code, Maj })
        foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, code, codeGreffe, ct))
        {
            var reference = new ParametresV2(flux.Reference);
            Demande? demande = null;
            var etat = EtatsFluxEntrant.Integre;
            string? erreur = null;
            var maintenant = DateTime.Now;
            await using var tx = (SqlTransaction)await greffe.BeginTransactionAsync(ct);
            var geste = new GesteEnCours(greffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
                new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), maintenant, numeros);
            var fichiersCrees = new List<string>();
            try
            {
                var m = Lire(codeGreffe, code, flux.Piece(Technique)!.Contenu, flux.Piece(Fonctionnel)!.Contenu, flux.Flux!);
                demande = await RapprocherAsync(geste, m, ct);
                var creation = demande is null;
                if (creation && code == Maj) throw new InvalidDataException("Mise à jour sans formalité d'origine.");
                var dejaIntegre = demande is not null && await DejaIntegreAsync(geste, demande.Liasse, flux.Id, ct);
                if (demande is null)
                    demande = await CreerAsync(geste, m, flux, ct);
                else if (!dejaIntegre && demande.Etat is "V" or "O" or "T")
                {
                    etat = EtatsFluxEntrant.Annule;
                    erreur = "Mise à jour annulée : demande validée, refusée ou terminée.";
                }
                else if (!dejaIntegre && demande.Etat == "Y")
                    throw new InvalidDataException("Demande en attente de dépôt des pièces.");
                else if (!dejaIntegre)
                    await RegulariserAsync(geste, m, flux, demande, ct);
                if (!dejaIntegre && etat == EtatsFluxEntrant.Integre)
                {
                    if (m.Forme.Element("greffesCarts") is { } panier)
                    {
                        if (!int.TryParse(Requis(panier, "total"), out var total)) throw new InvalidDataException("Montant du panier invalide.");
                        await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_INPI_MONTANT_TTC=@total WHERE AFFRE_ID_AFFRE=@a", ct,
                            new SqlParameter("@total", total / 100m), new SqlParameter("@a", demande.Affaire));
                    }
                    await DeposerAsync(geste, flux, demande.Liasse, !creation, dossierPieces, fichiersCrees, ct);
                }
                reference.Fixer("CreateDemat", creation || (dejaIntegre && code == Code) ? "Oui" : "Non").Fixer("NumDemande", demande.Numero)
                    .Fixer("Proc", demande.Processus).Fixer("NomDemande", demande.Nom);
                await tx.CommitAsync(ct);
            }
            catch (Exception e)
            {
                await tx.RollbackAsync(CancellationToken.None);
                foreach (var chemin in fichiersCrees) File.Delete(chemin);
                if (e is not (SqlException or IOException or InvalidOperationException or UnauthorizedAccessException or InvalidDataException)) throw;
                demande = null;
                etat = EtatsFluxEntrant.ErreurIntegration;
                erreur = e switch
                {
                    SqlException sql => $"Écriture de la formalité impossible (SQL {sql.Number}).",
                    IOException or UnauthorizedAccessException => "Dépôt des pièces impossible.",
                    _ => e.Message
                };
            }
            if (erreur is not null) erreurs.Add($"Formalité INPI, flux {flux.Id} : {erreur}");
            await FluxEntrants.FinirFluxAsync(commune, flux.Id, etat, demande?.Id, reference.ToString(), erreur, maintenant, ct);
        }
        return erreurs;
    }

    // LiasseCfeEdiV2.IntegrerRigInpiForma : sérialiser la lecture et la création, y compris si deux passages se chevauchent.
    private static async Task<Demande?> RapprocherAsync(GesteEnCours geste, Message m, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT l.DMTLCF_ID_DMTLCF, l.DMTLCF_NUM_CREFO, l.DMTLCF_NUMERO_NATIONAL_INPI, l.DMTLCF_ORIGINE,
                   d.DMND_ID_DMND, d.DMND_ID_AFFRE, d.DMND_NUM_DEMANDE, d.DMND_CODE_PROSS, d.DMND_NOM, d.DMND_ETAT_DEMANDE
            FROM v2.DEMAT_LIASSE_CFE l WITH (UPDLOCK,HOLDLOCK)
            LEFT JOIN v2.DEMANDE d ON d.DMND_ID_DMND=l.DMTLCF_ID_DMND
            WHERE (l.DMTLCF_NUM_CREFO=@id AND l.DMTLCF_ORIGINE='INPI_FORMA') OR l.DMTLCF_NUMERO_NATIONAL_INPI=@nat
            """, ct, new SqlParameter("@id", m.Id), new SqlParameter("@nat", m.Numero));
        if (!await r.ReadAsync(ct)) return null;
        if (r[1].ToString()!.Trim() != m.Id || r[3].ToString()!.Trim() != Code)
            throw new InvalidDataException("Numéro national INPI déjà associé à une autre demande.");
        if (r[2].ToString()!.Trim() != m.Numero || r.IsDBNull(4) || r.IsDBNull(5))
            throw new InvalidDataException("Numéro national, demande ou affaire d'origine incohérents.");
        var demande = new Demande(r.GetInt32(4), r.GetInt32(5), r.GetInt32(0), r[6].ToString()!.Trim(), r[7].ToString()!.Trim(),
            r[8].ToString()!.Trim(), r[9].ToString()!.Trim());
        if (await r.ReadAsync(ct)) throw new InvalidDataException("Plusieurs formalités correspondent à cette demande.");
        return demande;
    }

    // Si la base du greffe a validé avant une interruption de la base commune, terminer uniquement le flux.
    private static async Task<bool> DejaIntegreAsync(GesteEnCours geste, int liasse, int flux, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT 1 FROM v2.DEMAT_LIASSE_CFE WHERE DMTLCF_ID_DMTLCF=@l AND DMTLCF_ID_FLUENT=@f
            UNION ALL SELECT 1 FROM v2.DEMAT_MAJFO WHERE MAJFO_ID_DMTLCF=@l AND MAJFO_ID_FLUENT=@f AND MAJFO_SENS='E'
            """, ct, new SqlParameter("@l", liasse), new SqlParameter("@f", flux));
        return await r.ReadAsync(ct);
    }

    private static async Task<Demande> CreerAsync(GesteEnCours g, Message m, FluxEntrantAIntegrer f, CancellationToken ct)
    {
        int? dossier = null;
        string? gestion = null;
        string processus;
        if (m.Nature == "M")
        {
            await using var r = await g.LireAsync("""
                SELECT TOP(1) Id, NumeroGestion, TypeRcs FROM rec.DossierRcs
                WHERE Siren=@s AND DateRadiation IS NULL AND TypeRcs<>'AC' ORDER BY DateImmatriculation DESC, Id DESC
                """, ct, new SqlParameter("@s", m.Siren));
            if (!await r.ReadAsync(ct)) throw new InvalidDataException("Modification sans dossier RCS actif dans ce greffe.");
            dossier = r.GetInt32(0);
            gestion = r.GetString(1).Trim();
            processus = "M" + r.GetString(2).Trim();
        }
        else
        {
            // LiasseCfe2016.CodeProcessusImmat, création simple dans le ressort.
            var lettre = "A";
            if (m.Personne == "M")
            {
                // fix-ok: LectureV2.ExigerLecture refusait le point-virgule littéral de STRING_SPLIT dès la première création B1_C.
                // Le séparateur est une donnée de la liste des formes juridiques.
                await using var r = await g.LireAsync("""
                    SELECT DISTINCT RTRIM(R_FORMEJURID_FILE_NUM_GESTION) FROM v2.FORME_JURIDIQUE_UTI
                    CROSS APPLY STRING_SPLIT(R_FORMEJURID_VALEUR_NFEAI_RECEP,@separateur) c WHERE TRIM(c.value)=@forme
                    """, ct, new SqlParameter("@separateur", SqlDbType.VarChar, 1) { Value = ";" }, new SqlParameter("@forme", m.Juridique ?? ""));
                if (!await r.ReadAsync(ct) || r.IsDBNull(0)) throw new InvalidDataException("Forme juridique non reconnue.");
                lettre = r.GetString(0);
                if (await r.ReadAsync(ct)) throw new InvalidDataException("Forme juridique ambiguë.");
            }
            processus = lettre switch { "A" or "B" => lettre + "1_C", "D" => "D1", _ => throw new InvalidDataException("Registre non pris en charge.") };
        }

        var nom = m.Designation + (m.Liaison.StartsWith('J') || m.Liaison.StartsWith('H') ? " " + m.Liaison : "");
        if (m.Service.Element("EDF")?.Element("C11")?.Value is { Length: > 0 } avant && avant != ".") nom += " - corrige la liasse n° " + avant;
        nom = FluxEntrants.Couper(nom, 255)!;
        var (demande, refus) = await CreationV2.CreerDemandeAsync(g, processus, CreationV2.EtatQualifiee, ct);
        if (demande is null) throw new InvalidOperationException(refus);
        var (_, motif) = await CreationV2.EnregistrerDemandeAsync(g, demande.Id, processus, CreationV2.EtatQualifiee, ct);
        if (motif is not null) throw new InvalidOperationException(motif);
        var action = await g.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
        {
            ["IdDossier"] = dossier, ["DateArrivee"] = g.Maintenant.Date, ["CodeProcessus"] = processus,
            ["EtatInfo"] = "1", ["EtatAction"] = "1", ["SurNotification"] = false
        }, ct);
        await g.EcrireAsync("""
            UPDATE v2.AFFAIRE SET AFFRE_LIBELLE=LEFT(@libelle,70),
                AFFRE_ID_UTLST_CREATION=(SELECT TOP(1) IdV2 FROM soc.Compte WHERE CompteWindows=@agent ORDER BY Id)
            WHERE AFFRE_ID_AFFRE=@affaire
            """, ct, new SqlParameter("@libelle", "Liasse portail avec paiement " + m.Liaison),
            new SqlParameter("@agent", DematComptesAnnuels.AgentEdi), new SqlParameter("@affaire", demande.IdAffaire));
        await g.EcrireAsync("""
            UPDATE v2.ARRIVEE SET ARRV_MODE_ARRIVEE='EDI' WHERE ARRV_ID_ARRV=(SELECT DMND_ID_ARRV FROM v2.DEMANDE WHERE DMND_ID_DMND=@id)
            """, ct, new SqlParameter("@id", demande.Id));
        await g.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM=@nom, DMND_NUM_INDICATIF=@gestion, DMND_ID_DSRCS=@dossier, DMND_ID_ACTRC=@action,
               DMND_ARRIVEE_SAISIE=1, DMND_NUM_LIAISON=@liaison, DMND_EN_COURS=0, DMND_ETAT_DEMANDE='Q',
               DMND_ID_UTLST=(SELECT TOP(1) IdV2 FROM soc.Compte WHERE CompteWindows=@agent ORDER BY Id),
               DMND_NOM_UTILISATEUR=ISNULL((SELECT TOP(1) Nom FROM soc.Compte WHERE CompteWindows=@agent ORDER BY Id),@agent)
            WHERE DMND_ID_DMND=@id
            """, ct, new SqlParameter("@nom", nom), new SqlParameter("@gestion", (object?)gestion ?? DBNull.Value),
            new SqlParameter("@dossier", (object?)dossier ?? DBNull.Value), new SqlParameter("@action", action), new SqlParameter("@liaison", m.Liaison),
            new SqlParameter("@agent", DematComptesAnnuels.AgentEdi), new SqlParameter("@id", demande.Id));
        if (string.IsNullOrEmpty(m.Siren))
            await g.InsererAsync("v2.AVISIR", "AVSIR_ID_AVSIR", new Dictionary<string, object?>
            {
                ["AVSIR_NLIAISON"] = m.Liaison, ["AVSIR_CODE_GREFFE"] = f.CodeGreffe, ["AVSIR_STATUT"] = "2",
                ["AVSIR_DATERECU"] = g.Maintenant, ["AVSIR_INHIBE_EVENEMENT"] = false, ["AVSIR_SIREN"] = Requis(m.References, "siren"),
                ["AVSIR_NIC"] = Requis(m.References, "nicSiege"), ["AVSIR_NIC_SIEGE"] = Requis(m.References, "nicSiege"),
                ["AVSIR_CODE_NAF"] = Requis(m.References, "nafSiege").Replace(".", ""),
                ["AVSIR_CODE_NAF_2"] = m.References.Element("nafEtablissementPrincipal")?.Value.Replace(".", "")
            }, ct);

        var idf = m.Service.Element("IDF")!;
        var liasse = await g.InsererAsync("v2.DEMAT_LIASSE_CFE", "DMTLCF_ID_DMTLCF", new Dictionary<string, object?>
        {
            ["DMTLCF_DATE_CREATION"] = g.Maintenant, ["DMTLCF_ETAT_TRAITEMENT"] = DematComptesAnnuels.EtatDematIntegre,
            ["DMTLCF_XML"] = Texte(f.Flux!), ["DMTLCF_XMLT"] = Texte(f.Piece(Fonctionnel)!.Contenu),
            ["DMTLCF_JSON_FONCTIONNEL"] = f.Piece(Json) is { } json ? Texte(json.Contenu) : null,
            ["DMTLCF_CODE_EMETTEUR"] = m.Emetteur, ["DMTLCF_NUM_LIAISON_EMETTEUR"] = m.Liaison,
            ["DMTLCF_AVEC_PAIEMENT"] = false, ["DMTLCF_DATE_SAISINE_C01"] = DematComptesAnnuels.Date(idf.Element("C01")?.Value),
            ["DMTLCF_DATE_TRANSMISSION_C04"] = DematComptesAnnuels.Date(idf.Element("C04")?.Value),
            ["DMTLCF_DATE_RECEP_EDI"] = g.Maintenant, ["DMTLCF_ID_FLUENT"] = f.Id, ["DMTLCF_ID_DMND"] = demande.Id,
            ["DMTLCF_ID_DSRCS"] = dossier, ["DMTLCF_NUM_GESTION"] = gestion, ["DMTLCF_ORIGINE"] = Code,
            ["DMTLCF_NUM_CREFO"] = m.Id, ["DMTLCF_NUMERO_NATIONAL_INPI"] = m.Numero, ["DMTLCF_ARCHIVAGE_ETAT"] = "1"
        }, ct);
        return new(demande.Id, demande.IdAffaire, liasse, demande.Numero, processus, nom, CreationV2.EtatQualifiee);
    }

    private static async Task RegulariserAsync(GesteEnCours g, Message m, FluxEntrantAIntegrer f, Demande demande, CancellationToken ct)
    {
        int ordre;
        await using (var r = await g.LireAsync("""
            SELECT ISNULL(MAX(MAJFO_NUM_ORDRE),1)+1 FROM v2.DEMAT_MAJFO WHERE MAJFO_ID_DMTLCF=@l AND MAJFO_SENS='E'
            """, ct, new SqlParameter("@l", demande.Liasse)))
        {
            await r.ReadAsync(ct);
            ordre = r.GetInt32(0);
        }
        await g.InsererAsync("v2.DEMAT_MAJFO", "MAJFO_ID_MAJFO", new Dictionary<string, object?>
        {
            ["MAJFO_ID_DMTLCF"] = demande.Liasse, ["MAJFO_ID_DMND"] = demande.Id, ["MAJFO_ID_FLUENT"] = f.Id,
            ["MAJFO_SENS"] = "E", ["MAJFO_DATE_CREATION"] = g.Maintenant, ["MAJFO_CLOTUREE"] = false,
            ["MAJFO_NUM_ORDRE"] = ordre, ["MAJFO_EMETTEUR"] = m.Emetteur, ["MAJFO_INDICE_TRANS"] = Requis(m.Forme, "id"),
            ["MAJFO_XML_FONCTIONNEL"] = Texte(f.Flux!), ["MAJFO_XML_TECHNIQUE"] = Texte(f.Piece(Fonctionnel)!.Contenu),
            ["MAJFO_JSON_FONCTIONNEL"] = f.Piece(Json) is { } json ? Texte(json.Contenu) : null
        }, ct);
    }

    private sealed record TypePiece(string Code, string[] Correspondances, string Categorie, int? Abrege, int? Ordre);

    // FluxGenerique.DeposerPiecesInpi : l'indice est celui du catalogue, le rang est celui de l'écran.
    private static async Task DeposerAsync(GesteEnCours g, FluxEntrantAIntegrer f, int liasse, bool maj, string racine,
        List<string> fichiersCrees, CancellationToken ct)
    {
        var types = new List<TypePiece>();
        await using (var r = await g.LireAsync("""
            SELECT RTRIM(t.R_TYPEPJCREF_VALEUR),t.R_TYPEPJCREF_INPI_PJ,t.R_TYPEPJCREF_CATEG_PJ,
                   a.R_ABREGEPIEC_NUM_ORDRE,t.R_TYPEPJCREF_NUM_ORDRE
            FROM v2.TYPE_PJ_CREFO t LEFT JOIN v2.ABREGE_PIECE a ON a.R_ABREGEPIEC_VALEUR=t.R_TYPEPJCREF_ABREGE_PIECE
            ORDER BY t.R_TYPEPJCREF_NUM_ORDRE, t.R_TYPEPJCREF_VALEUR
            """, ct))
            while (await r.ReadAsync(ct))
                types.Add(new(r.GetString(0), r[1].ToString()!.Split(';', StringSplitOptions.TrimEntries), r[2].ToString()!.Trim(),
                    r.IsDBNull(3) ? null : Convert.ToInt32(r[3]), r.IsDBNull(4) ? null : Convert.ToInt32(r[4])));

        var dossier = Path.Combine(racine, f.CodeGreffe, Code, liasse.ToString("D10", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(dossier);
        var anciennes = new Dictionary<string, int>();
        var rangs = new List<(int Id, TypePiece Type)>();
        if (maj)
        {
            await using var r = await g.LireAsync("""
                SELECT DMCOPJ_ID_DMCOPJ,DMCOPJ_ID_INPI,DMCOPJ_INDICE,DMCOPJ_TYPE_PJ_CREFO FROM v2.DEMAT_CREFO_PJ
                WHERE DMCOPJ_ID_DMTLCF=@l ORDER BY DMCOPJ_NUM_ORDRE
                """, ct, new SqlParameter("@l", liasse));
            while (await r.ReadAsync(ct))
            {
                var id = r.GetInt32(0);
                if (Convert.ToInt32(r[2]) != -1) anciennes.Add(r[1].ToString()!.Trim(), id);
                rangs.Add((id, types.First(t => t.Code == r.GetString(3).Trim())));
            }
        }
        var meta = f.Piece(Catalogue)!.Contenu;
        var liste = Xml(meta, "ArrayOfAttachment").Elements("Attachment").ToDictionary(Identifiant);
        int indice = 0;
        foreach (var p in PieceInpi.Lire(meta))
        {
            indice++;
            var cle = p.Id.ToString(CultureInfo.InvariantCulture);
            var existe = anciennes.Remove(cle, out var ancien);
            if (p.Conformite == "INVALID") continue;
            var retire = maj && p.Conformite == "REMOVED";
            if (existe)
            {
                if (retire || (p.Conformite == "REPLACED" && liste[p.Id].Element("replacedBy") is not null))
                    await g.EcrireAsync("""
                        UPDATE v2.DEMAT_CREFO_PJ SET DMCOPJ_ETAT_INFOGREFFE='Modification',
                            DMCOPJ_SUPPRIME=CASE WHEN @retire=1 THEN 1 ELSE DMCOPJ_SUPPRIME END,
                            DMCOPJ_DATE_SUPPRIME=CASE WHEN @retire=1 THEN @le ELSE DMCOPJ_DATE_SUPPRIME END WHERE DMCOPJ_ID_DMCOPJ=@id
                        """, ct, new SqlParameter("@retire", retire), new SqlParameter("@le", g.Maintenant), new SqlParameter("@id", ancien));
                continue;
            }
            var type = types.FirstOrDefault(t => t.Correspondances.Contains(p.TypeDocument)) ?? types.FirstOrDefault(t => t.Code == p.TypeDocument)
                ?? types.FirstOrDefault(t => t.Code == "JUSTIF-T6") ?? throw new InvalidDataException("Type de pièce non référencé.");
            var nom = cle + "-" + p.NomDocument;
            var chemin = Path.Combine(dossier, nom);
            await using (var sortie = new FileStream(chemin, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fichiersCrees.Add(chemin);
                await sortie.WriteAsync(f.Piece(nom)!.Contenu, ct);
            }
            var id = await g.InsererAsync("v2.DEMAT_CREFO_PJ", "DMCOPJ_ID_DMCOPJ", new Dictionary<string, object?>
            {
                ["DMCOPJ_ID_DMTLCF"] = liasse, ["DMCOPJ_ID_INPI"] = cle, ["DMCOPJ_INDICE"] = indice, ["DMCOPJ_NUM_ORDRE"] = indice,
                ["DMCOPJ_DATE_CREATION"] = DematComptesAnnuels.Date(liste[p.Id].Element("created")?.Value, true) ?? g.Maintenant,
                ["DMCOPJ_TYPE_PJ_CREFO"] = type.Code, ["DMCOPJ_NOM_FICHIER"] = nom, ["DMCOPJ_SUPPRIME"] = retire,
                ["DMCOPJ_DATE_SUPPRIME"] = retire ? g.Maintenant : null, ["DMCOPJ_ETAT_INFOGREFFE"] = retire ? "Modification" : maj ? "Nouvelle" : null
            }, ct);
            rangs.Add((id, type));
        }
        foreach (var ancien in anciennes.Values)
            await g.EcrireAsync("""
                UPDATE v2.DEMAT_CREFO_PJ SET DMCOPJ_SUPPRIME=1,DMCOPJ_DATE_SUPPRIME=@le WHERE DMCOPJ_ID_DMCOPJ=@id AND DMCOPJ_SUPPRIME=0
                """, ct, new SqlParameter("@le", g.Maintenant), new SqlParameter("@id", ancien));
        int rang = 0;
        foreach (var p in rangs.OrderBy(t => t.Type.Categorie).ThenBy(t => t.Type.Abrege).ThenBy(t => t.Type.Ordre))
            await g.EcrireAsync("UPDATE v2.DEMAT_CREFO_PJ SET DMCOPJ_NUM_ORDRE=@rang WHERE DMCOPJ_ID_DMCOPJ=@id", ct,
                new SqlParameter("@rang", ++rang), new SqlParameter("@id", p.Id));
    }
}

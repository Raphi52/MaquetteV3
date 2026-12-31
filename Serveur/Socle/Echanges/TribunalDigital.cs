using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES SAISINES DU TRIBUNAL DIGITAL (lot 17 du plan-9ec7f16d, 23/12/2026).
//
// SOURCE (RIG v2) : les saisines n'arrivent PAS par EdiFluxTRID mais par Edi\DLL\EdiMetier\EdiFluxGeneriqueJud (EDI « CREFO_JUD » et « MAJFO_JUD ») :
//   1. RECEVOIR (CREFOJudEdiEntrant.cs) : un zip porte N saisines ; chacune devient un flux de l'EDI de son type (son XML fonctionnel) et un dossier zip
//      (son XML technique et ses pieces) ;
//   2. INTEGRER (FluxGeneriqueJud._IntegrationCREFO) : l'affaire « CREFO TriDig », la demande qualifiee du processus qui la traitera, l'encaissement du
//      paiement par carte, la ligne DEMAT_TRIBUNAL_DIGITAL_CREFO. Les ecrans de la V3 la traitent deja (« Injonctions de payer », « Ordonnances du
//      président », « Instance judiciaire », « Transmission de documents », « Tribunal digital ») ;
//   3. REPONDRE (MAJFOJudEdiSortant.cs) : chaque saisine traitee (etat « 2 ») donne sa mise a jour, validation ou refus du greffe ; les reponses d'un
//      greffe partent par zips de cent ;
//   4. LES RETOURS du portail (_IntegrationMAJFO) : acceptee, transmise, recue par le tribunal digital (etat 4), rejetee (etat 9, son motif).
// Les documents du greffe vers le portail (EdiFluxTRID) sont dans TribunalDigitalDocuments.cs. Les courriels d'information : CourrielsEchanges.cs.
// ============================================================

/// <summary>Les reglages de l'echange : le code de la plateforme, le partenaire CFT, le dossier des schemas, le nom du greffe, les codes Extelia.</summary>
public sealed record ReglagesTribunalDigital(string Destinataire, string? IdfCft, string DossierSchemas, string NomGreffe, IReadOnlyDictionary<string, GreffeInfogreffe> Greffes)
{
    public const string Plateforme = "JUDI";

    /// <summary>EXTELIA_FICHIER_TYPE « MAJFO » : la version ecrite dans le fichier.</summary>
    public const string Version = "V2014.01";
}

/// <summary>Un fichier de reponses construit, ou une reponse impossible.</summary>
public sealed record FichierTribunalDigital(int? IdFichier, string? Nom, string? Chemin, IReadOnlyList<int> Saisines, string? Erreur);

public static class SaisinesTribunalDigital
{
    public const string CodeRecu = "CREFO_JUD", CodeReponse = "MAJFO_JUD", CodeNumTransmission = "MAJFOJUDI";

    /// <summary>MAX_PAQUET_FLUX_SORTANTS (MAJFOJudEdiSortant.cs).</summary>
    public const int Paquet = 100;

    /// <summary>Le numero d'affaire recu n'est pas (ou est plusieurs fois) au greffe : la saisine attend une correction (_CreateDematTriDigCREFO).</summary>
    public const string EtatAffaireIntrouvable = "10";

    /// <summary>L'EDI de chaque type de saisine (EnumExtensions.GetEdiInterne) et le processus de sa demande (_IntegrationCREFO).</summary>
    public static readonly IReadOnlyDictionary<string, (string Edi, string Processus)> Types = new Dictionary<string, (string, string)>
    {
        ["TD_ASSIGNATION"] = ("CREFO_JUD_ASSIGN", "CJUD_TRIDIG"), ["TD_OPP_INJ_PAYER"] = ("CREFO_JUD_OPP_IP", "MJUD_TRIDIG"), ["TD_OUV_PROC_COLL"] = ("CREFO_JUD_OUV_PC", "CJUD_TRIDIG"),
        ["TD_RQT_INJ_PAYER"] = ("CREFO_JUD_REQ_IP", "IPE_TRIDIG"), ["TD_RQT_JUGE_COMM"] = ("CREFO_JUD_REQ_JC", "EJC_TRIDIG"), ["TD_RQT_PRESIDENT"] = ("CREFO_JUD_REQ_OP", "OPE_TRIDIG"),
        ["TD_TRANS_DOCUMENT"] = ("CREFO_JUD_TRANS_DOC", "DOC_TRIDIG"),
    };

    // ================================================================================================= 1. RECEVOIR

    /// <summary>Inscrit un fichier recu et ses flux, un par saisine ou par retour. Rend le refus (null : pris, ou deja recu). Tout ou rien.</summary>
    public static async Task<string?> RecevoirAsync(SqlConnection commune, ReglagesTribunalDigital reglages, string nom, byte[] contenu, string? origine, DateTime maintenant, CancellationToken ct)
    {
        var decode = MessagesExtelia.Decoder(nom);
        var codeEdi = (decode?.Type, decode?.Plateforme) switch
        {
            ("CREFO", _) => CodeRecu, ("MAJFO", _) => CodeReponse, ("CRENV", DocumentsTribunalDigital.Plateforme) => DocumentsTribunalDigital.CodeRetour,
            ("ARGEN" or "CTGEN", DocumentsTribunalDigital.Plateforme or ReglagesTribunalDigital.Plateforme) => (decode!.Plateforme == ReglagesTribunalDigital.Plateforme ? CodeReponse : DocumentsTribunalDigital.CodeEnvoi)
                + (decode.Type == "ARGEN" ? SuffixeAccuse : SuffixeCompteRendu), _ => null,
        };
        if (decode is null || codeEdi is null) return "ce nom n'est pas celui d'un fichier du tribunal digital (types CREFO, MAJFO, CRENV, ARGEN et CTGEN attendus)";
        if (codeEdi is not (CodeRecu or CodeReponse)) return await RecevoirXmlAsync(commune, reglages, codeEdi, decode, nom, contenu, origine, maintenant, ct);
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        if (await MessagesExtelia.DejaRecuAsync(commune, tx, codeEdi, contenu, ct) is not null) return null;
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, codeEdi, nom, "ZIP", contenu, EtatsFichierEntrant.Recu, maintenant, origine, null, null, ct);
        string? erreur = null, nomTechnique = null;
        byte[]? technique = null;
        await tx.SaveAsync("flux", ct);
        try
        {
            var greffe = MessagesExtelia.Greffe(decode, reglages.Greffes) ?? throw new InvalidDataException("Impossible de récupérer le code greffe dans le nom fichier entrant");
            using var zip = new ZipArchive(new MemoryStream(contenu), ZipArchiveMode.Read);
            var entree = MessagesExtelia.XmlTechnique(zip) ?? throw new InvalidDataException("Erreur de lecture du fichier zip : aucun XML technique (séquence 001)");
            (technique, nomTechnique) = (MessagesExtelia.Octets(entree), entree.Name);
            if (MessagesExtelia.Valider(technique, Path.Combine(reglages.DossierSchemas, "EdiFluxGenerique", codeEdi == CodeRecu ? "dmat_crefo.xsd" : "dmat_majfo.xsd")) is { } invalide)
                throw new InvalidDataException("Erreur lors de la vérification du Xsd, " + invalide);
            foreach (var i in Enumerable.Range(0, MessagesExtelia.Lire(technique).DocumentElement!.SelectNodes("formalite")!.Count))
            {
                // Le message d'une seule saisine : l'en-tete recu et sa formalite.
                var unitaire = MessagesExtelia.Lire(technique);
                var toutes = unitaire.DocumentElement!.SelectNodes("formalite")!.Cast<XmlNode>().ToList();
                foreach (var autre in toutes.Where((_, j) => j != i)) unitaire.DocumentElement.RemoveChild(autre);
                var formalite = toutes[i];
                var numero = MessagesExtelia.Valeur(formalite, "identifiantFormalite/numeroFormalite");
                if (codeEdi == CodeReponse)
                {
                    await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, CodeReponse, greffe, "XML", MessagesExtelia.Ecrire(unitaire), null, "Formalité N°:" + numero, maintenant, ct);
                    continue;
                }
                var type = MessagesExtelia.Valeur(formalite, "identifiantFormalite/typeFormalite");
                if (!Types.TryGetValue(type, out var t)) throw new InvalidDataException($"Erreur lors de la récupération du nom interne de l'EDI : type de formalité « {type} »");
                byte[]? fonctionnel = null;
                using var dossier = new MemoryStream();
                using (var archive = new ZipArchive(dossier, ZipArchiveMode.Create, leaveOpen: true))
                {
                    void Ranger(string fichier, byte[] octets) { using var s = archive.CreateEntry(fichier, CompressionLevel.Optimal).Open(); s.Write(octets); }
                    Ranger(entree.Name, MessagesExtelia.Ecrire(unitaire));
                    foreach (XmlNode piece in formalite.SelectNodes("pieceJointe")!)
                    {
                        var fichier = MessagesExtelia.Valeur(piece, "fichierPieceJointe");
                        var octets = zip.GetEntry(fichier) is { } e ? MessagesExtelia.Octets(e) : throw new InvalidDataException($"Impossible de trouver la pièce jointe {fichier} dans le fichier zip {nom}");
                        if (MessagesExtelia.Valeur(piece, "typePieceJointe") == "XML_FONCTIONNEL" && MessagesExtelia.Valeur(piece, "formatPieceJointe") == "XML") fonctionnel = octets;
                        Ranger(fichier, octets);
                    }
                }
                var idFlux = await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, t.Edi, greffe, "XML", fonctionnel, null,
                    $"Formalité N°:{numero} - Nom:{MessagesExtelia.Valeur(formalite, "nomFormalite")}", maintenant, ct);
                await FluxEntrants.AjouterPieceAsync(commune, tx, idFlux, $"{type}-{numero}.zip", "ZIP", $"Dossier pour la formalité N° {numero}", dossier.ToArray(), maintenant, ct);
            }
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or IOException)
        {
            await tx.RollbackAsync("flux", ct);
            erreur = e.Message;
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, maintenant, technique, nomTechnique, ct);
        await tx.CommitAsync(ct);
        return erreur;
    }

    /// <summary>L'accuse de reception et le compte rendu de traitement d'un fichier envoye, et le compte rendu des documents : un XML seul, sans archive.</summary>
    private static async Task<string?> RecevoirXmlAsync(SqlConnection commune, ReglagesTribunalDigital reglages, string codeEdi, MessagesExtelia.NomDecode decode, string nom, byte[] contenu, string? origine,
                                                        DateTime maintenant, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        if (await MessagesExtelia.DejaRecuAsync(commune, tx, codeEdi, contenu, ct) is not null) return null;
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, codeEdi, nom, "XML", contenu, EtatsFichierEntrant.Recu, maintenant, origine, null, null, ct);
        string? erreur = null;
        await tx.SaveAsync("flux", ct);
        try
        {
            var greffe = MessagesExtelia.Greffe(decode, reglages.Greffes) ?? throw new InvalidDataException("Impossible de récupérer le code greffe dans le nom fichier entrant");
            var schema = codeEdi == DocumentsTribunalDigital.CodeRetour ? Path.Combine("EdiTRID", "trid_crenv.xsd") : Path.Combine("EdiFluxGenerique", codeEdi.EndsWith(SuffixeAccuse, StringComparison.Ordinal) ? "argen.xsd" : "ctgen.xsd");
            if (MessagesExtelia.Valider(contenu, Path.Combine(reglages.DossierSchemas, schema)) is { } invalide) throw new InvalidDataException("Erreur lors de la vérification du Xsd, " + invalide);
            if (codeEdi == DocumentsTribunalDigital.CodeRetour) await DocumentsTribunalDigital.RecevoirRetourAsync(commune, tx, idFichier, greffe, contenu, maintenant, ct);
            else await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, codeEdi, greffe, "XML", contenu, null, MessagesExtelia.Valeur(MessagesExtelia.Lire(contenu).DocumentElement, "nomFichierRecu"), maintenant, ct);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException)
        {
            await tx.RollbackAsync("flux", ct);
            erreur = e.Message;
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, maintenant, null, null, ct);
        await tx.CommitAsync(ct);
        return erreur;
    }

    // ================================================================================================= 2 et 4. INTEGRER

    /// <summary>« MAJFO_JUD_AR », « FLUX_TRID_CT »... : ce que la plateforme dit d'un fichier envoye.</summary>
    private const string SuffixeAccuse = "_AR", SuffixeCompteRendu = "_CT";

    private static readonly string[] CodesAIntegrer = [.. Types.Values.Select(t => t.Edi), CodeReponse, DocumentsTribunalDigital.CodeRetour,
        .. new[] { CodeReponse, DocumentsTribunalDigital.CodeEnvoi }.SelectMany(c => new[] { c + SuffixeAccuse, c + SuffixeCompteRendu })];

    /// <summary>DocapostAREdiEntrant, DocapostCTEdiEntrant : le fichier envoye est accuse, puis traite (TC), rejete en partie (RP) ou en entier (RT) ; un rejet passe
    /// le fichier en erreur avec ses motifs et se dit au journal. Sert aussi a BRIS (RegistresEuropeens.cs), dont le code d'envoi n'est pas celui de l'accuse.</summary>
    internal static async Task<string> AccuseAsync(SqlConnection commune, GesteEnCours geste, FluxEntrantAIntegrer flux, List<string> aDire, CancellationToken ct, string? codeEnvoi = null, string plateforme = "Tribunal digital")
    {
        var doc = MessagesExtelia.Lire(flux.Flux ?? []).DocumentElement;
        var (nom, accuse) = (MessagesExtelia.Valeur(doc, "nomFichierRecu"), flux.CodeEdi.EndsWith(SuffixeAccuse, StringComparison.Ordinal));
        (int Id, bool Deja)? fichier = null;
        await using (var cmd = new SqlCommand("SELECT TOP (1) Id, AccuseRecuLe FROM edi.FichierSortant WHERE Nom = @n AND CodeEdi = @c ORDER BY Id DESC", commune))
        {
            cmd.Parameters.AddWithValue("@n", nom);
            cmd.Parameters.AddWithValue("@c", codeEnvoi ?? flux.CodeEdi[..^SuffixeAccuse.Length]);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) fichier = (r.GetInt32(0), !r.IsDBNull(1));
        }
        if (fichier is not { } f) throw new InvalidOperationException($"Impossible de trouver le fichier envoyé correspondant au fichier {nom}");
        if (accuse && f.Deja) throw new InvalidOperationException($"On a déjà accusé réception du fichier {nom}");
        var le = MessagesExtelia.Date(doc, "dateHeureFichierRecu") ?? throw new InvalidOperationException($"L'accusé du fichier {nom} n'a pas de date");
        var traitement = doc?.SelectSingleNode("traitementFichier");
        var etat = accuse ? null : traitement?.SelectSingleNode("accepte") is not null ? "TC" : traitement?.SelectSingleNode("rejetFormalite") is not null ? "RP" : "RT";
        var motifs = etat is null or "TC" ? null : string.Join("\r\n", traitement!.SelectNodes(".//*[codeErreur]")!.Cast<XmlNode>().Select(e => $"{MessagesExtelia.Valeur(e, "codeErreur")} - {MessagesExtelia.Valeur(e, "libelleErreur")}"));
        await using (var cmd = new SqlCommand((accuse ? "UPDATE edi.FichierSortant SET AccuseRecuLe = @le, IdFichierAccuse = (SELECT IdFichier FROM edi.FluxEntrant WHERE Id = @f) WHERE Id = @id"
            : "UPDATE edi.FichierSortant SET CompteRenduLe = @le, EtatCompteRendu = @e, IdFichierCompteRendu = (SELECT IdFichier FROM edi.FluxEntrant WHERE Id = @f), Erreur = ISNULL(@m, Erreur), Etat = CASE WHEN @m IS NULL THEN Etat ELSE 7 END WHERE Id = @id"), commune))
        {
            cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = le });
            cmd.Parameters.AddWithValue("@f", flux.Id);
            cmd.Parameters.AddWithValue("@id", f.Id);
            if (!accuse) { cmd.Parameters.AddWithValue("@e", etat); cmd.Parameters.Add(new SqlParameter("@m", SqlDbType.NVarChar, -1) { Value = (object?)motifs ?? DBNull.Value }); }
            await cmd.ExecuteNonQueryAsync(ct);
        }
        if (accuse && flux.CodeEdi.StartsWith(DocumentsTribunalDigital.CodeEnvoi, StringComparison.Ordinal)) await DocumentsTribunalDigital.AccuseAsync(commune, geste, f.Id, le, ct);
        if (motifs is not null) aDire.Add($"{plateforme} : le portail a rejeté {(etat == "RP" ? "une partie du" : "le")} fichier {nom} : {motifs}");
        return "";
    }

    public static async Task<bool> FluxAIntegrerAsync(SqlConnection commune, string greffe, CancellationToken ct)
    {
        foreach (var code in CodesAIntegrer)
            if (await FluxEntrants.FluxAIntegrerAsync(commune, code, greffe, ct)) return true;
        return false;
    }

    public static async Task<BilanRpva> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, DistributeurNumeros numeros, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (integres, erreurs, aDire, courriels) = (0, 0, new List<string>(), new List<CourrielEchange>());
        foreach (var code in CodesAIntegrer)
            foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, code, greffe, ct))
            {
                ct.ThrowIfCancellationRequested();
                var le = maintenant();
                (int? ligne, string? erreur, var reference) = (null, null, flux.Reference ?? "");
                var aEcrire = new List<CourrielEchange>();
                await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
                {
                    try
                    {
                        var geste = MessagesExtelia.Geste(baseGreffe, tx, le, numeros);
                        string suite;
                        if (code.EndsWith(SuffixeAccuse, StringComparison.Ordinal) || code.EndsWith(SuffixeCompteRendu, StringComparison.Ordinal)) suite = await AccuseAsync(commune, geste, flux, aDire, ct);
                        else (ligne, suite) = code switch
                        {
                            CodeReponse => await RetourAsync(commune, geste, flux, ct), DocumentsTribunalDigital.CodeRetour => await DocumentsTribunalDigital.RetourAsync(commune, geste, flux, ct),
                            _ => await SaisineAsync(geste, flux, aDire, aEcrire, ct),
                        };
                        reference += suite;
                        await tx.CommitAsync(ct);
                    }
                    catch (Exception e) when (e is SqlException or InvalidOperationException or InvalidDataException or XmlException or FormatException)
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        (ligne, erreur) = (null, e.Message);
                    }
                }
                await FluxEntrants.FinirFluxAsync(commune, flux.Id, erreur is null ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration, ligne, reference, erreur, le, ct);
                if (erreur is null) { integres++; courriels.AddRange(aEcrire); }
                else { erreurs++; aDire.Add($"{code}, flux entrant {flux.Id} : {erreur}"); }
            }
        return new BilanRpva(integres, erreurs, aDire) { Courriels = courriels };
    }

    private static XmlNode Formalite(byte[]? technique)
        => MessagesExtelia.Lire(technique ?? []).DocumentElement?.SelectSingleNode("formalite") ?? throw new InvalidOperationException("Erreur lors de la désérialisation du xmlt : aucune formalité");

    /// <summary>_IntegrationCREFO : la saisine, sa demande, son paiement et son dossier. Une saisine deja integree est refusee (cle type + emetteur + numero).</summary>
    private static async Task<(int Ligne, string Suite)> SaisineAsync(GesteEnCours geste, FluxEntrantAIntegrer flux, List<string> aDire, List<CourrielEchange> courriels, CancellationToken ct)
    {
        var dossier = flux.Pieces.FirstOrDefault() ?? throw new InvalidOperationException("Erreur lors de la récupération de la pièce jointe 'Dossier pour la formalité'");
        using var zip = new ZipArchive(new MemoryStream(dossier.Contenu), ZipArchiveMode.Read);
        var formalite = Formalite(MessagesExtelia.XmlTechnique(zip) is { } technique ? MessagesExtelia.Octets(technique) : null);
        string I(string champ) => MessagesExtelia.Valeur(formalite, "identifiantFormalite/" + champ);
        var (type, emetteur, numero) = (I("typeFormalite"), I("codePartenaireEmetteur"), I("numeroFormalite"));
        await using (var r = await geste.LireAsync("""
            SELECT 1 FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO WITH (UPDLOCK, HOLDLOCK) WHERE DTDCREFO_TYPE_FORMALITE = @t AND DTDCREFO_CODE_EMETTEUR = @e AND DTDCREFO_NUM_CREFO = @n
            """, ct, new SqlParameter("@t", type), new SqlParameter("@e", emetteur), new SqlParameter("@n", numero)))
            if (await r.ReadAsync(ct)) throw new InvalidOperationException($"Impossible d'intégrer le CREFO car il existe déjà un enregistrement dans la table DEMAT_TRIBUNAL_DIGITAL_CREFO pour la formalité n° {numero}");

        var fonctionnel = flux.Flux is { Length: > 0 } f ? MessagesExtelia.Lire(f).DocumentElement : null;
        var affaire = type is "TD_OPP_INJ_PAYER" or "TD_TRANS_DOCUMENT" ? MessagesExtelia.Valeur(fonctionnel, "numeroAffaire") : "";
        var processus = type == "TD_RQT_PRESIDENT" && MessagesExtelia.Valeur(fonctionnel, "natureRequete") is "PREV_CONCILIATION" or "PREV_MANDAT_AD_HOC" ? "EPR_TRIDIG" : Types[type].Processus;
        var (instances, role) = (new List<int>(), "");
        if (affaire.Length > 0)
            await using (var r = await geste.LireAsync("SELECT Id AS INSTN_ID_INSTN, NumeroRole AS INSTN_NUM_ROLE FROM pcol.Instance WHERE NumeroRole = @n", ct, new SqlParameter("@n", affaire)))
                while (await r.ReadAsync(ct)) { instances.Add(r.GetInt32(0)); role = r.GetString(1).Trim(); }
        var introuvable = affaire.Length > 0 && instances.Count != 1;

        var demande = await MessagesExtelia.DemandeAsync(geste, processus, "CREFO TriDig",
            $"TD {LecteurTribunalDigital.Formalites[type]} : {numero} - {MessagesExtelia.Valeur(formalite, "nomFormalite")}", "EDI", ct);
        await PaiementAsync(geste, demande, formalite, zip, ct);
        var guid = Guid.NewGuid().ToString("D");
        // Le dossier : RIG v2 l'archive dans VidiGED (base JUDICIAIRE) sous ce GUID ; la V3 dans la base du greffe, sous le meme lien.
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = guid.ToUpperInvariant(), ["GDRG_EXTENSION"] = "zip", ["GDRG_FICHIER"] = dossier.Contenu, ["GDRG_NOM_FICHIER"] = dossier.Nom, ["GDRG_REFERENCE"] = dossier.Reference,
            ["GDRG_LOGIN_NT_ARCHIVAGE"] = MessagesExtelia.AgentEdi, ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        }, ct);
        var id = await geste.InsererAsync("v2.DEMAT_TRIBUNAL_DIGITAL_CREFO", "DTDCREFO_ID_DTDCREFO", new Dictionary<string, object?>
        {
            ["DTDCREFO_DATE_CREATION"] = geste.Maintenant, ["DTDCREFO_ETAT_DEMAT"] = introuvable ? EtatAffaireIntrouvable : AvocatsRpva.EtatIntegre, ["DTDCREFO_TYPE_FORMALITE"] = type,
            ["DTDCREFO_CODE_EMETTEUR"] = emetteur, ["DTDCREFO_NUM_CREFO"] = numero, ["DTDCREFO_ID_DMND"] = demande.Id, ["DTDCREFO_NUM_AFFAIRE"] = affaire.Length > 0 ? affaire : null,
            ["DTDCREFO_GUID_VIDIGED"] = guid, ["DTDCREFO_ID_INSTN"] = affaire.Length > 0 && !introuvable ? instances[0] : null, ["DTDCREFO_INDICE_TRANSMISSION"] = 0,
        }, ct);
        if (introuvable) courriels.Add(CourrielsEchanges.SaisineSansAffaire(flux.CodeGreffe, geste.Base.Database, type, demande.Numero, numero, affaire, id, geste.Maintenant));
        courriels.Add(CourrielsEchanges.Saisine(flux.CodeGreffe, geste.Base.Database, type, demande.Numero, geste.Maintenant));
        if (introuvable)
            aDire.Add($"Tribunal digital, formalité {numero} (demande {demande.Numero}) : le numéro d'affaire {affaire} est introuvable au greffe. Corrigez-le (une transmission de document porte parfois le numéro de la procédure), ou refusez la demande.");
        return (id, (role.Length > 0 && !introuvable ? " / " + role : "") + " / " + demande.Numero);
    }

    /// <summary>_CreerEncaissementVentilation : le paiement par carte du dossier (piece XML_PAIEMENT) ; un compte au greffe ou un montant nul n'encaisse rien.</summary>
    private static async Task PaiementAsync(GesteEnCours geste, CreationV2.DemandeCreee demande, XmlNode formalite, ZipArchive zip, CancellationToken ct)
    {
        var piece = formalite.SelectNodes("pieceJointe")!.Cast<XmlNode>().FirstOrDefault(p => MessagesExtelia.Valeur(p, "typePieceJointe") == "XML_PAIEMENT");
        if (piece is null || zip.GetEntry(MessagesExtelia.Valeur(piece, "fichierPieceJointe")) is not { } entree) return;
        if (MessagesExtelia.Lire(MessagesExtelia.Octets(entree)).DocumentElement?.SelectSingleNode("paiementCarteBleue") is not { } carte
            || !decimal.TryParse(MessagesExtelia.Valeur(carte, "montantPaiement"), NumberStyles.Number, CultureInfo.GetCultureInfo("fr-FR"), out var montant) || montant == 0) return;
        var (le, reference) = (MessagesExtelia.Date(carte, "dateHeurePaiement"), MessagesExtelia.Valeur(carte, "referencePaiement"));
        await MessagesExtelia.EncaisserAsync(geste, demande, montant, (MessagesExtelia.Valeur(carte, "identitePayeur/nomPayeur") + " " + MessagesExtelia.Valeur(carte, "identitePayeur/prenomPayeur")).Trim(),
            $"paiement internet : {reference} le {le?.ToString("dd/MM/yyyy 'à' HH:mm:ss", CultureInfo.InvariantCulture)}", "EDI", reference, le, ct);
    }

    /// <summary>_IntegrationMAJFO : ce que le portail dit d'une reponse du greffe. Un rejet garde son motif, sur la saisine et sur la reponse envoyee.</summary>
    private static async Task<(int Ligne, string Suite)> RetourAsync(SqlConnection commune, GesteEnCours geste, FluxEntrantAIntegrer flux, CancellationToken ct)
    {
        var formalite = Formalite(flux.Flux);
        string I(string champ) => MessagesExtelia.Valeur(formalite, "identifiantFormalite/" + champ);
        (int Id, string Etat, int? Instance, string? Role, string? Demande)? lue = null;
        await using (var r = await geste.LireAsync("""
            SELECT c.DTDCREFO_ID_DTDCREFO, ISNULL(c.DTDCREFO_ETAT_TRAITEMENT_RIG, '') AS Etat, i.Id AS INSTN_ID_INSTN, i.NumeroRole AS INSTN_NUM_ROLE, d.NumeroDemande AS DMND_NUM_DEMANDE FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO AS c
            LEFT JOIN pcol.Instance AS i ON i.Id = c.DTDCREFO_ID_INSTN LEFT JOIN rcs.Demande AS d ON d.Id = c.DTDCREFO_ID_DMND
            WHERE c.DTDCREFO_TYPE_FORMALITE = @t AND c.DTDCREFO_CODE_EMETTEUR = @e AND c.DTDCREFO_NUM_CREFO = @n
            """, ct, new SqlParameter("@t", I("typeFormalite")), new SqlParameter("@e", I("codePartenaireEmetteur")), new SqlParameter("@n", I("numeroFormalite"))))
            if (await r.ReadAsync(ct)) lue = (r.GetInt32(0), r.GetString(1).Trim(), r["INSTN_ID_INSTN"] as int?, (r["INSTN_NUM_ROLE"] as string)?.Trim(), r["DMND_NUM_DEMANDE"] as string);
        if (lue is not { } saisine)
            throw new InvalidOperationException($"Impossible d'intégrer le MAJFO car il n'existe pas d'enregistrement dans la table DEMAT_TRIBUNAL_DIGITAL_CREFO pour la formalité n° {I("numeroFormalite")}");
        if (saisine.Etat == "A" && saisine.Instance is null) throw new InvalidOperationException("Pas d'instance liée à la formalité");
        var etats = formalite.SelectNodes("majEtatSes/etatFormalite")!.Cast<XmlNode>().Where(e => MessagesExtelia.Valeur(e, "typeEtat") == "EMIS_PAR_SES").ToList();
        if (formalite.SelectSingleNode("majEtatSes") is null) throw new InvalidOperationException($"Impossible d'intégrer le MAJFO car il ne s'agit pas d'une mise à jour des états SES pour la formalité n° {I("numeroFormalite")}");

        // Chaque retour efface le rejet precedent.
        var maj = new Dictionary<string, object?> { ["DTDCREFO_ERREUR_SES"] = null, ["DTDCREFO_DATE_SES_REJETEE"] = null };
        var motif = "";
        foreach (var e in etats)
        {
            var le = MessagesExtelia.Date(e, "dateHeureEtat");
            switch (MessagesExtelia.Valeur(e, "codeEtat"))
            {
                case "MAJ_FOR_ACCEPTEE_SES": maj["DTDCREFO_DATE_SES_ACCEPTEE"] = le; break;
                case "MAJ_FOR_TRANSMISE": maj["DTDCREFO_DATE_SES_TRANSMISION_TRIDIG"] = le; break;
                case "MAJ_FOR_RECUE_PART": (maj["DTDCREFO_DATE_TRIDIG_RECU"], maj["DTDCREFO_ETAT_DEMAT"]) = (le, AvocatsRpva.EtatValide); break;
                case "MAJ_FOR_REJETEE_SES":
                    maj["DTDCREFO_DATE_SES_REJETEE"] = le;
                    var fautes = e.SelectNodes("erreurFormalite")!.Cast<XmlNode>().ToList();
                    for (var i = 0; i < fautes.Count; i++)
                    {
                        string F(string champ) => MessagesExtelia.Valeur(fautes[i], champ);
                        motif += (fautes.Count > 1 ? $"- Erreur N°{i + 1}\r\n" : "") + $"{F("codeErreur")} - {F("libelleErreur")}\r\n{F("fichierEnErreur")}\r\n{F("rubriqueEnErreur")} - {F("valeurEnErreur")}\r\n";
                    }
                    break;
                case var autre: throw new InvalidOperationException($"Impossible d'intégrer le MAJFO car le code « {autre} » n'est pas une mise à jour pour la formalité n° {I("numeroFormalite")}");
            }
        }
        if (motif.Length > 0) (maj["DTDCREFO_ERREUR_SES"], maj["DTDCREFO_ETAT_DEMAT"]) = (motif, AvocatsRpva.EtatRejete);

        // La reponse visee : la seule de la saisine, sinon celle de cet indice de transmission.
        int? reponse = null;
        await using (var cmd = new SqlCommand("SELECT Id, Flux FROM edi.FluxSortant WHERE CodeEdi = @edi AND CodeGreffe = @g AND RigId = @r ORDER BY Id", commune))
        {
            cmd.Parameters.AddWithValue("@edi", CodeReponse);
            cmd.Parameters.AddWithValue("@g", flux.CodeGreffe);
            cmd.Parameters.AddWithValue("@r", saisine.Id);
            var reponses = new List<(int Id, byte[]? Flux)>();
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct)) reponses.Add((r.GetInt32(0), r["Flux"] as byte[]));
            reponse = reponses.Count == 1 ? reponses[0].Id : reponses.Where(x => x.Flux is not null && MessagesExtelia.Valeur(Formalite(x.Flux), "identifiantTransmission/indiceTransmission")
                == MessagesExtelia.Valeur(formalite, "identifiantTransmissionInitial/indiceTransmission")).Select(x => (int?)x.Id).FirstOrDefault();
        }
        // RIG v2 refuse un retour sans reponse envoyee ; une reponse partie de RIG v2 avant la bascule n'est pas dans la V3 : son retour est applique, et dit.
        var k = 0;
        var noms = maj.Keys.ToDictionary(c => c, _ => $"@v{k++}");
        await geste.EcrireAsync($"UPDATE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO SET {string.Join(", ", noms.Select(n => $"{n.Key} = {n.Value}"))} WHERE DTDCREFO_ID_DTDCREFO = @id", ct,
            [new SqlParameter("@id", saisine.Id), .. maj.Select(m => new SqlParameter(noms[m.Key], m.Value is DateTime ? SqlDbType.DateTime : SqlDbType.NVarChar) { Value = m.Value ?? DBNull.Value })]);
        if (motif.Length > 0 && reponse is { } idReponse)
        {
            await using var cmd = new SqlCommand("UPDATE edi.FluxSortant SET Etat = @e, Erreur = @m WHERE Id = @id", commune);
            cmd.Parameters.AddWithValue("@e", EtatsFluxSortant.ErreurIntegration);
            cmd.Parameters.AddWithValue("@m", motif);
            cmd.Parameters.AddWithValue("@id", idReponse);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        return (saisine.Id, (saisine.Etat == "R" ? " / Refus" : "") + (saisine.Role is { Length: > 0 } role ? " / " + role : "") + " / " + saisine.Demande);
    }

    // ================================================================================================= 3. REPONDRE

    public static async Task<bool> ReponsesDuesAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ETAT_DEMAT = '2'", baseGreffe);
        return await cmd.ExecuteScalarAsync(ct) is not null || (await FluxSortants.AReunirAsync(commune, null, CodeReponse, [greffe], ct)).Count > 0;
    }

    /// <summary>ExtraireRig puis ConstruireFichier : la reponse de chaque saisine traitee, reunies par zips de cent, deposes et NON ENVOYES.</summary>
    public static async Task<IReadOnlyList<FichierTribunalDigital>> RepondreAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, SqlConnection baseGreffe, string greffe,
        ReglagesTribunalDigital reglages, string dossierSortie, Func<DateTime> maintenant, CancellationToken ct)
    {
        var codes = reglages.Greffes.TryGetValue(greffe, out var c) ? c : throw new InvalidOperationException($"Le greffe {greffe} n'a pas ses codes Extelia (Echanges:TribunalDigital:{greffe}:CodeClient, CodeAbonne).");
        var schema = Path.Combine(reglages.DossierSchemas, "EdiFluxGenerique", "dmat_majfo.xsd");
        var resultats = new List<FichierTribunalDigital>();
        var ids = new List<int>();
        await using (var cmd = new SqlCommand("SELECT DTDCREFO_ID_DTDCREFO FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ETAT_DEMAT = '2' ORDER BY DTDCREFO_ID_DTDCREFO", baseGreffe))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        foreach (var id in ids)
        {
            var le = maintenant();
            (byte[]? octets, var reference, string? erreur, var indice) = (null, "", null, 0);
            try
            {
                (var doc, reference, indice) = await ComposerAsync(commune, baseGreffe, greffe, id, codes, reglages, le, ct);
                octets = MessagesExtelia.Ecrire(doc);
                if (MessagesExtelia.Valider(octets, schema) is { } invalide) erreur = "Erreur lors de la vérification du Xsd, " + invalide;
            }
            catch (InvalidOperationException e) { erreur = e.Message; }
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            await FluxSortants.EcrireAsync(commune, tx, CodeReponse, greffe, id, erreur is null ? EtatsFluxSortant.Extrait : EtatsFluxSortant.ErreurExtraction, octets, "XML",
                FluxEntrants.Couper(reference, FluxEntrants.LongueurReference), erreur is null ? null : "Erreur lors de la construction du flux : " + erreur, le, ct);
            await using (var maj = new SqlCommand("UPDATE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO SET DTDCREFO_ETAT_DEMAT = @e, DTDCREFO_INDICE_TRANSMISSION = ISNULL(@i, DTDCREFO_INDICE_TRANSMISSION) WHERE DTDCREFO_ID_DTDCREFO = @id", baseGreffe))
            {
                maj.Parameters.AddWithValue("@e", erreur is null ? AvocatsRpva.EtatEnvoye : AvocatsRpva.EtatErreurEnvoi);
                maj.Parameters.Add(new SqlParameter("@i", SqlDbType.Int) { Value = erreur is null ? indice : DBNull.Value });
                maj.Parameters.AddWithValue("@id", id);
                await maj.ExecuteNonQueryAsync(ct);
            }
            await tx.CommitAsync(ct);
            if (erreur is not null) resultats.Add(new FichierTribunalDigital(null, null, null, [id], $"Tribunal digital, saisine {id} : {erreur}"));
        }

        while (true)
        {
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var flux = (await FluxSortants.AReunirAsync(commune, tx, CodeReponse, [greffe], ct)).Take(Paquet).ToList();
            if (flux.Count == 0) return resultats;
            var le = maintenant();
            var doc = Entete(codes, reglages, le);
            foreach (var f in flux) doc.DocumentElement!.AppendChild(doc.ImportNode(Formalite(f.Flux), true));
            var numero = await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, CodeNumTransmission, greffe, ct);
            string Nom(string type, int sequence, string extension) => DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, le, type, sequence, ReglagesTribunalDigital.Plateforme, extension);
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            using (var s = zip.CreateEntry(Nom("XMLTC", 1, "xml"), CompressionLevel.Optimal).Open())
                s.Write(MessagesExtelia.Ecrire(doc));
            var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, CodeReponse, "ZIP", reglages.IdfCft, le, ct);
            Directory.CreateDirectory(dossierSortie);
            var chemin = Path.Combine(dossierSortie, Nom("MAJFO", -1, "zip"));
            await FluxSortants.FinirFichierAsync(commune, tx, idFichier, Path.GetFileName(chemin), ms.ToArray(), chemin, [.. flux.Select(f => f.Id)], le, ct);
            await File.WriteAllBytesAsync(chemin, ms.ToArray(), ct);
            await tx.CommitAsync(ct);
            resultats.Add(new FichierTribunalDigital(idFichier, Path.GetFileName(chemin), chemin, [.. flux.Select(f => f.RigId ?? 0)], null));
        }
    }

    /// <summary>L'en-tete DMAT_MAJFO : la declaration « utf-8 » en minuscules et aucun nom de schema (AmiSerialisation, ClearXmlns).</summary>
    private static XmlDocument Entete(GreffeInfogreffe codes, ReglagesTribunalDigital reglages, DateTime le)
    {
        var doc = new XmlDocument { XmlResolver = null };
        doc.AppendChild(doc.CreateXmlDeclaration("1.0", "utf-8", ""));
        var racine = MessagesExtelia.Noeud(doc, "DMAT_MAJFO");
        MessagesExtelia.Ajouter(racine, "version", ReglagesTribunalDigital.Version);
        MessagesExtelia.Ajouter(racine, "emetteur", codes.CodeClient + codes.CodeAbonne);
        MessagesExtelia.Ajouter(racine, "destinataire", reglages.Destinataire);
        MessagesExtelia.Ajouter(racine, "dateHeureGenerationXml", le);
        return doc;
    }

    /// <summary>« ... : 9387575 - OSDGE » a la fin du nom de la demande : le nom de la saisine quand son dossier est reste chez RIG v2.</summary>
    // Refusee, la demande porte aussi « - REJET - Num Dossier : ... » (PROC_VTRID).
    private static readonly Regex NomDansLaDemande = new(@" : (\d+) - (.+?)\s*(?: - REJET - Num Dossier : .*)?$", RegexOptions.CultureInvariant);

    /// <summary>_CreerMAJFO : la validation ou le refus du greffe, puis la cloture ; une saisine acceptee dit son numero d'affaire. Aucune ecriture.</summary>
    internal static async Task<(XmlDocument Document, string Reference, int Indice)> ComposerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, int id, GreffeInfogreffe codes,
        ReglagesTribunalDigital reglages, DateTime le, CancellationToken ct)
    {
        string type, emetteur, numero, etat, motif, role, demande, nomDemande;
        int indice;
        DateTime traiteLe;
        await using (var cmd = new SqlCommand("""
            SELECT c.DTDCREFO_TYPE_FORMALITE t, c.DTDCREFO_CODE_EMETTEUR e, c.DTDCREFO_NUM_CREFO n, ISNULL(c.DTDCREFO_ETAT_TRAITEMENT_RIG, '') s, ISNULL(c.DTDCREFO_MOTIF_REJET, '') m, ISNULL(c.DTDCREFO_INDICE_TRANSMISSION, -1) i,
                   ISNULL(x.NumeroRole, '') r, d.NumeroDemande d, ISNULL(d.Nom, '') nd, COALESCE(d.ValideeLe, d.ModifieeLe, c.DTDCREFO_DATE_TRAITEMENT_RIG) le
            FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO AS c JOIN rcs.Demande AS d ON d.Id = c.DTDCREFO_ID_DMND LEFT JOIN pcol.Instance AS x ON x.Id = c.DTDCREFO_ID_INSTN WHERE c.DTDCREFO_ID_DTDCREFO = @id
            """, baseGreffe))
        {
            cmd.Parameters.AddWithValue("@id", id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Impossible de charger la saisine d'id {id} et sa demande sur le greffe {greffe}");
            string T(string colonne) => ((string)r[colonne]).Trim();
            (type, emetteur, numero, etat, motif, role, demande, nomDemande) = (T("t"), T("e"), T("n"), T("s"), (string)r["m"], T("r"), T("d"), T("nd"));
            (indice, traiteLe) = ((int)r["i"] + 1, (DateTime)r["le"]);
        }
        if (etat is not ("A" or "R")) throw new InvalidOperationException("L'état de traitement de la formalité de RIG est indéterminé");
        if (etat == "A" && role.Length == 0) throw new InvalidOperationException("Pas d'instance liée à la formalité");
        var (nomFormalite, refEmetteur, refDeclarant) = await DossierRecuAsync(commune, greffe, type, id, ct)
            ?? (NomDansLaDemande.Match(nomDemande) is { Success: true } m && m.Groups[1].Value == numero ? m.Groups[2].Value : "", null, null);

        var doc = Entete(codes, reglages, le);
        var f = MessagesExtelia.Noeud(doc.DocumentElement!, "formalite");
        var partenaire = "G" + codes.CodeGreffeExtelia;
        XmlElement Bloc(XmlNode parent, string nom, params (string Nom, string? Valeur)[] champs)
        {
            var n = MessagesExtelia.Noeud(parent, nom);
            foreach (var (champ, valeur) in champs) if (valeur is not null) MessagesExtelia.Ajouter(n, champ, valeur);
            return n;
        }
        Bloc(f, "identifiantFormalite", ("typeFormalite", type), ("codePartenaireEmetteur", emetteur), ("numeroFormalite", numero));
        Bloc(f, "emetteurMiseAJour", ("codePartenaire", partenaire), ("codeEdi", partenaire), ("libelleIntervenant", reglages.NomGreffe));
        Bloc(f, "identifiantTransmission", ("typeFormalite", type), ("codePartenaireEmetteur", partenaire), ("indiceTransmission", indice.ToString(CultureInfo.InvariantCulture)));
        MessagesExtelia.Ajouter(f, "nomFormalite", nomFormalite);
        var maj = Bloc(Bloc(f, "majFormalite", ("referenceFormaliteEmetteur", refEmetteur), ("referenceFormaliteDeclarant", refDeclarant), ("referenceFormalitePartenaire", demande)), "miseAJourFormalite");
        var quand = traiteLe.ToString("s", CultureInfo.InvariantCulture);
        Bloc(maj, "etatFormalite", ("indiceEtat", "1"), ("dateHeureEtat", quand), ("typeEtat", "INTERNE"), ("codeEtat", etat == "A" ? "VALIDATION_GREFFE" : "REFUS_GREFFE"), ("commentaireEtat", etat == "R" ? motif : null));
        Bloc(maj, "etatFormalite", ("indiceEtat", "2"), ("dateHeureEtat", quand), ("typeEtat", "DECLENCHEUR"), ("codeEtat", "FORMALITE_CLOTUREE"));
        if (etat == "A")
            Bloc(Bloc(maj, "donneeFormalite", ("indiceDonneeFormalite", "1"), ("typeDonneeFormalite", "SIMPLE")), "donneeFonctionnelle", ("codeDonnee", "NUMERO_AFFAIRE"), ("valeurDonnee", role));
        return (doc, $"Formalité N°{numero} / {(etat == "A" ? role : "Refus")} / {demande}", indice);
    }

    /// <summary>Le nom et les references de la saisine, dans le dossier que la V3 a recu ; null si RIG v2 l'avait recue.</summary>
    private static async Task<(string Nom, string? Emetteur, string? Declarant)?> DossierRecuAsync(SqlConnection commune, string greffe, string type, int id, CancellationToken ct)
    {
        if (!Types.TryGetValue(type, out var t)) return null;
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) p.Contenu FROM edi.FluxEntrant AS x JOIN edi.PieceJointeEntrant AS p ON p.IdFlux = x.Id WHERE x.CodeEdi = @edi AND x.CodeGreffe = @g AND x.RigId = @r AND x.Etat = 2 ORDER BY x.Id DESC, p.Id
            """, commune);
        cmd.Parameters.AddWithValue("@edi", t.Edi);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@r", id);
        if (await cmd.ExecuteScalarAsync(ct) is not byte[] dossier) return null;
        using var zip = new ZipArchive(new MemoryStream(dossier), ZipArchiveMode.Read);
        if (MessagesExtelia.XmlTechnique(zip) is not { } entree) return null;
        var formalite = Formalite(MessagesExtelia.Octets(entree));
        string? V(string champ) => formalite.SelectSingleNode(champ)?.InnerText;
        return (V("nomFormalite") ?? "", V("referenceFormaliteEmetteur"), V("referenceFormaliteDeclarant"));
    }
}

/// <summary>
/// LES SAISINES DU TRIBUNAL DIGITAL AU FIL DE LA JOURNEE. ETEINT PAR DEFAUT (« Echanges:TribunalDigital:Greffes » vide). A remplir pour l'allumer, depuis la
/// base EDI de RIG v2 : Greffes, DossierReception, DossierSchemas (le dossier qui contient EdiFluxGenerique\dmat_*.xsd), Destinataire, IdfCft, et par
/// greffe « 3801:CodeClient », « 3801:CodeAbonne », « 3801:CodeGreffeExtelia », « 3801:Nom ». Les documents du greffe vers le portail ne partent que si
/// DestinataireDocuments est rempli (le code de la plateforme TRID ; schemas EdiTRID\trid_*.xsd).
/// </summary>
public sealed class EchangeTribunalDigital(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration,
                                           ILogger<EchangeTribunalDigital> log, Courriels.ServiceCourriels? courriels = null)
    : EchangeJudiciaire(catalogue, commune, numeros, journal, supervision, configuration, log, courriels)
{
    public const string NomTraitement = "echanges-tribunal-digital";

    public override string Nom => NomTraitement;
    protected override string Section => "TribunalDigital";

    private string? DestinataireDocuments => Reglage("DestinataireDocuments");

    protected override IReadOnlyDictionary<string, TypeFichierInfogreffe> Accuses
    {
        get
        {
            var types = new[] { SaisinesTribunalDigital.CodeRecu, SaisinesTribunalDigital.CodeReponse }.ToDictionary(c => c, c => new TypeFichierInfogreffe(c + "_AR", "ARGEN", "JUDI", "ARGENJUDI", Exige("Destinataire")));
            if (DestinataireDocuments is { } d) types[DocumentsTribunalDigital.CodeRetour] = new TypeFichierInfogreffe("FLUX_TRID_AR", "ARGEN", "TRID", "ARGENTRID", d);
            return types;
        }
    }

    private ReglagesTribunalDigital Reglages(string greffe) => new(Exige("Destinataire"), Reglage("IdfCft"), Exige("DossierSchemas"), Exige($"{greffe}:Nom"), CodesGreffes());

    protected override bool EstDuGreffe(string nomFichier, string greffe)
        => MessagesExtelia.Decoder(nomFichier) is not { } n || (MessagesExtelia.Greffe(n, CodesGreffes()) is not { } g || string.Equals(g, greffe, StringComparison.OrdinalIgnoreCase));

    protected override Task<bool> AIntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => SaisinesTribunalDigital.FluxAIntegrerAsync(commune, greffe, ct);
    protected override Task<bool> APreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
        => ReponsesOuDocumentsAsync(commune, baseGreffe, greffe, ct);

    private async Task<bool> ReponsesOuDocumentsAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
        => await SaisinesTribunalDigital.ReponsesDuesAsync(commune, baseGreffe, greffe, ct)
           || DestinataireDocuments is not null && await DocumentsTribunalDigital.DusAsync(commune, baseGreffe, greffe, DateTime.Now, ct);

    protected override Task<string?> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] contenu, string chemin, CancellationToken ct)
        => SaisinesTribunalDigital.RecevoirAsync(commune, Reglages(greffe), nom, contenu, chemin, DateTime.Now, ct);

    protected override async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var bilan = await SaisinesTribunalDigital.IntegrerAsync(commune, baseGreffe, greffe, Numeros, () => DateTime.Now, ct);
        if (bilan.Integres > 0) Log.LogInformation("Tribunal digital, greffe {Greffe} : {Integres} saisines et retours intégrés", greffe, bilan.Integres);
        return [.. bilan.ADire, .. await EcrireAuxGreffesAsync(greffe, bilan.Courriels, ct)];
    }

    protected override async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var fichiers = await SaisinesTribunalDigital.RepondreAsync(commune, Commune.OuvrirAsync, baseGreffe, greffe, Reglages(greffe), DossierSortie, () => DateTime.Now, ct);
        if (DestinataireDocuments is { } destinataire)
            fichiers = [.. fichiers, .. await DocumentsTribunalDigital.EnvoyerAsync(commune, Commune.OuvrirAsync, baseGreffe, greffe, Reglages(greffe), destinataire, Numeros, DossierSortie, () => DateTime.Now, ct)];
        foreach (var f in fichiers.Where(f => f.Chemin is not null)) Log.LogInformation("Tribunal digital : {Nom} construit ({Reponses} réponses ou documents), déposé dans {Chemin}, non envoyé", f.Nom, f.Saisines.Count, f.Chemin);
        return [.. fichiers.Where(f => f.Erreur is not null).Select(f => f.Erreur!)];
    }
}

using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES ECHANGES AVEC LES AVOCATS, RPVA / RPJC (lot 17 du plan-9ec7f16d, 23/12/2026).
//
// SOURCE (RIG v2, Edi\DLL\EdiMetier) : EdiRPJCEnr (enrolements), EdiRPJCIns (inscriptions), EdiRPJCRen (renvois), EdiRPJCTrCnc (conclusions),
// EdiRPJC (accuses de la plateforme). Quatre familles, le meme trajet :
//   1. RECEVOIR (TraiterFichier) : un fichier de la plateforme (zip pour un enrolement et des conclusions, XML pour le reste) devient UN flux --
//      le noeud de la demande, reecrit seul -- et ses pieces ;
//   2. INTEGRER (IntegrerRig) : le flux devient une ligne de DEMAT_RPJC_* ; un enrolement cree aussi sa demande CJUDINFOG et l'encaissement du
//      paiement par carte ; un renvoi pose la note d'audience de l'appel d'affaire vise ;
//   3. REPONDRE (ExtraireRig puis ConstruireFichier) : chaque demande que le greffe a traitee (etat « 2 ») donne un XML valide par son schema, un
//      fichier par reponse ;
//   4. LES ACCUSES (RPJCCTEdiEntrant, RPJCAREdiEntrant) : le compte rendu de traitement passe la demande a l'etat 4 (valide) ou 9 (rejete, motif).
// La V3 n'envoie rien : le fichier est construit et depose dans le dossier de sortie.
// ECARTS NOMMES : les courriels d'information au greffe et a la hotline (fluent.EnvoyerMailInfo, SendMail) ne partent pas, leur contenu utile va au
// journal technique ; une note d'audience n'est plus coupee silencieusement.
// ============================================================

/// <summary>Une famille d'echange : ses codes EDI, son noeud, ses types de fichiers Extelia (EDI_SORTANT, EDI_ENTRANT de la base EDI), ses schemas.</summary>
public sealed record FamilleRpva(string CodeEdi, string TypeRecu, string Racine, string Noeud, string SchemaRecu, string TypeReponse, string RacineReponse,
                                 string SchemaReponse, string VersionReponse, string CodeNumTransmission, bool Zip, string Table, string Prefixe, string Cle)
{
    public static readonly FamilleRpva Enrolement = new("DEMAT_RPJC_ENR", "DEENR", "RPJC_DEENR", "demandeEnrolement", "rpjc_demande_enrolement.xsd", "CRENR", "RPJC_CRENR",
        "rpjc_reponse_enrolement.xsd", "V2007.01", "CRENRRPJC", true, "v2.DEMAT_RPJC_ENR", "RPJCE_", "RPJCE_ID_RPJCE");
    public static readonly FamilleRpva Inscription = new("DEMAT_RPJC_INS", "DEINS", "RPJC_DEINS", "demandeInscription", "rpjc_demande_inscription.xsd", "CRINS", "RPJC_CRINS",
        "rpjc_reponse_inscription.xsd", "V2007.01", "CRINSRPJC", false, "v2.DEMAT_RPJC_INS", "RPJCI_", "RPJCI_ID_RPJCI");
    public static readonly FamilleRpva Renvoi = new("DEMAT_RPJC_REN", "DEREN", "RPJC_DEREN", "demandeRenvoi", "rpjc_demande_renvoi.xsd", "CRREN", "RPJC_CRREN",
        "rpjc_reponse_renvoi.xsd", "V2007.01", "CRRENRPJC", false, "v2.DEMAT_RPJC_REN", "RPJCR_", "RPJCR_ID_RPJCR");
    public static readonly FamilleRpva Conclusions = new("DEMAT_RPJC_CNC", "TRCNC", "RPJC_TRCNC", "transmissionConclusions", "rpjc_transmission_conclusions.xsd", "AICNC", "RPJC_AICNC",
        "rpjc_accuse_integration_conclusions.xsd", "V2011.02", "AICNCRPJC", true, "v2.DEMAT_RPJC_TRCNC", "RPJCC_", "RPJCC_ID_RPJCC");

    public static readonly IReadOnlyList<FamilleRpva> Toutes = [Enrolement, Inscription, Renvoi, Conclusions];
}

/// <summary>Les reglages de l'echange : le code de la plateforme destinataire, le partenaire CFT, le dossier des schemas, les codes Extelia des greffes.</summary>
public sealed record ReglagesRpva(string Destinataire, string? IdfCft, string DossierSchemas, IReadOnlyDictionary<string, GreffeInfogreffe> Greffes)
{
    /// <summary>La plateforme des avocats dans le nom des fichiers (EDI_SORTANT.EDISOR_EXTELIA_PLATEFORME).</summary>
    public const string Plateforme = "RPJC";
}

/// <summary>Ce qu'une integration a fait.</summary>
public sealed record BilanRpva(int Integres, int EnErreur, IReadOnlyList<string> ADire)
{
    /// <summary>Les courriels d'information de ce passage, a remettre une fois tout ecrit (CourrielsEchanges.cs).</summary>
    public IReadOnlyList<CourrielEchange> Courriels { get; init; } = [];

    /// <summary>Les retours de parution integres (annonces legales), dont le courriel est unique par passage.</summary>
    public IReadOnlyList<RetourParution> Retours { get; init; } = [];
}

/// <summary>Une reponse construite.</summary>
public sealed record FichierRpva(int IdDemat, int IdFlux, int? IdFichier, string? Nom, string? Chemin, string? Erreur);

public static class AvocatsRpva
{
    /// <summary>Les processus de l'enrolement recu (Demande.CreateDemande(..., « CJUDINFOG »)) et son sequenceur de dossier (la ligne DEMAT_RPJC_ENR).</summary>
    public const string Processus = "CJUDINFOG", SequenceurEnrolement = "2I";

    /// <summary>eDematEtat : integre, traite par le greffe, envoye, valide ou rejete par la plateforme, erreur d'envoi.</summary>
    public const string EtatIntegre = "1", EtatTraite = "2", EtatEnvoye = "3", EtatValide = "4", EtatErreurEnvoi = "8", EtatRejete = "9";

    private const string CodeAccuseReception = "DEMAT_RPJC_AR", CodeCompteRendu = "DEMAT_RPJC_CT";

    // ================================================================================================= 1. RECEVOIR

    /// <summary>Inscrit un fichier recu et son flux. Rend le refus (null : pris, ou deja recu). Rien n'est ecrit dans la base du greffe.</summary>
    public static async Task<string?> RecevoirAsync(SqlConnection commune, ReglagesRpva reglages, string nom, byte[] contenu, string? origine, DateTime maintenant, CancellationToken ct)
    {
        var decode = MessagesExtelia.Decoder(nom);
        var greffe = decode is null ? null : MessagesExtelia.Greffe(decode, reglages.Greffes);
        var famille = FamilleRpva.Toutes.FirstOrDefault(f => f.TypeRecu == decode?.Type);
        var codeEdi = famille?.CodeEdi ?? decode?.Type switch { "CTFIC" => CodeCompteRendu, "ARFIC" => CodeAccuseReception, _ => null };
        if (decode is null || codeEdi is null) return "ce nom n'est pas celui d'un fichier des avocats (types DEENR, DEINS, DEREN, TRCNC, CTFIC, ARFIC attendus)";

        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        if (await MessagesExtelia.DejaRecuAsync(commune, tx, codeEdi, contenu, ct) is not null) return null;
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, codeEdi, nom, famille is { Zip: true } ? "ZIP" : "XML", contenu, EtatsFichierEntrant.Recu, maintenant,
            origine, null, null, ct);
        string? erreur;
        byte[]? technique = null;
        if (greffe is null) erreur = $"Impossible de récupérer le code du greffe de destination du fichier entrant d'id {idFichier}";
        else
        {
            await tx.SaveAsync("flux", ct);
            try
            {
                (erreur, technique) = famille is null ? await AccuseRecuAsync(commune, tx, idFichier, codeEdi, greffe, contenu, maintenant, ct)
                    : await FluxRecuAsync(commune, tx, idFichier, famille, greffe, decode, contenu, reglages, maintenant, ct);
            }
            catch (Exception e) when (e is InvalidDataException or XmlException or IOException) { erreur = $"Erreur lors du traitement du dépôt : {e.Message}"; }
            // Pas de decoupage partiel (TraiterFichier : le try global autour du flux et de ses pieces).
            if (erreur is not null) await tx.RollbackAsync("flux", ct);
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, maintenant, technique, null, ct);
        await tx.CommitAsync(ct);
        return erreur;
    }

    private static async Task<(string? Erreur, byte[]? Technique)> FluxRecuAsync(SqlConnection commune, SqlTransaction tx, int idFichier, FamilleRpva f, string greffe,
        MessagesExtelia.NomDecode nom, byte[] contenu, ReglagesRpva reglages, DateTime le, CancellationToken ct)
    {
        using var zip = f.Zip ? new ZipArchive(new MemoryStream(contenu), ZipArchiveMode.Read) : null;
        var xml = contenu;
        if (zip is not null)
        {
            if (MessagesExtelia.XmlTechnique(zip) is not { } entree) return ("Erreur de lecture du fichier zip : aucun XML technique (séquence 001)", null);
            xml = MessagesExtelia.Octets(entree);
        }
        if (MessagesExtelia.Valider(xml, Path.Combine(reglages.DossierSchemas, f.SchemaRecu)) is { } invalide) return ($"Erreur de parsing du xml technique : {invalide}", null);
        var doc = MessagesExtelia.Lire(xml);
        // Les inscriptions et les renvois comparent le greffe du nom et celui du contenu (RPJCInsEdiEntrant.cs, RPJCRenEdiEntrant.cs).
        if (!f.Zip && MessagesExtelia.Valeur(doc.DocumentElement, "destinataire") != nom.Client + nom.Abonne)
            return ("Le greffe est différent dans le nom de du fichier xml et dans le contenu", null);
        if (doc.DocumentElement!.SelectSingleNode(f.Noeud) is not { } noeud) return ($"Le nœud {f.Noeud} est absent", null);
        var reference = f == FamilleRpva.Inscription ? ReferenceInscription(noeud) : f == FamilleRpva.Renvoi ? MessagesExtelia.Valeur(noeud, "affaire/numeroAffaire") : null;
        var idFlux = await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, f.CodeEdi, greffe, "XML", MessagesExtelia.Ecrire(noeud), null, reference, le, ct);
        if (zip is not null)
        {
            var deja = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (XmlNode piece in noeud.SelectNodes(f == FamilleRpva.Enrolement ? "pieceJointe" : "documentParPartieRepresentee/pieceJointe")!)
            {
                var fichier = MessagesExtelia.Valeur(piece, "fichierPieceJointe");
                // Une piece citee pour deux parties n'est rangee qu'une fois (RPJCTrCncEdiEntrant : fluent.GetPieceJointe(nomPJ) == null).
                if (f == FamilleRpva.Conclusions && !deja.Add(fichier)) continue;
                var octets = zip.GetEntry(fichier) is { } e ? MessagesExtelia.Octets(e) : throw new InvalidDataException($"Impossible de trouver dans le zip la pièce jointe {fichier}");
                await FluxEntrants.AjouterPieceAsync(commune, tx, idFlux, fichier, "PDF", MessagesExtelia.Valeur(piece, "codeTypePieceJointe"), octets, le, ct);
            }
        }
        return (null, f.Zip ? xml : null);
    }

    /// <summary>GetReferencesFicXml de l'inscription : le nom et le prenom, ou la denomination, puis le CNBF.</summary>
    private static string ReferenceInscription(XmlNode demande)
    {
        var physique = demande.SelectSingleNode("identiteIntervenant/intervenantPersonnePhysique");
        var qui = physique ?? demande.SelectSingleNode("identiteIntervenant/intervenantPersonneMorale");
        var nom = physique is null ? MessagesExtelia.Valeur(qui, "denomination") : (MessagesExtelia.Valeur(qui, "nom") + " " + MessagesExtelia.Valeur(qui, "prenom")).TrimEnd();
        return nom + " " + MessagesExtelia.Valeur(qui, "identification/identificationAvocat/numeroCnbf");
    }

    /// <summary>Un accuse de la plateforme : un flux qui vise le fichier envoye (le nom recu), applique a l'integration.</summary>
    private static async Task<(string? Erreur, byte[]? Technique)> AccuseRecuAsync(SqlConnection commune, SqlTransaction tx, int idFichier, string codeEdi, string greffe, byte[] contenu,
                                                                                   DateTime le, CancellationToken ct)
    {
        var recu = MessagesExtelia.Valeur(MessagesExtelia.Lire(contenu).DocumentElement, "nomFichierRecu");
        if (recu.Length == 0) return ("L'accusé ne dit pas quel fichier il concerne (nomFichierRecu)", null);
        await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, codeEdi, greffe, "XML", contenu, null, recu, le, ct);
        return (null, null);
    }

    // ================================================================================================= 2. INTEGRER

    public static async Task<bool> FluxAIntegrerAsync(SqlConnection commune, string greffe, CancellationToken ct)
    {
        foreach (var code in FamilleRpva.Toutes.Select(f => f.CodeEdi).Append(CodeCompteRendu).Append(CodeAccuseReception))
            if (await FluxEntrants.FluxAIntegrerAsync(commune, code, greffe, ct)) return true;
        return false;
    }

    /// <summary>Integre tous les flux recus du greffe, un par un, chacun tout ou rien. Un flux refuse garde son erreur ; les autres passent.</summary>
    public static async Task<BilanRpva> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, DistributeurNumeros numeros, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (integres, erreurs, aDire, courriels) = (0, 0, new List<string>(), new List<CourrielEchange>());
        foreach (var code in FamilleRpva.Toutes.Select(f => f.CodeEdi).Append(CodeAccuseReception).Append(CodeCompteRendu))
            foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, code, greffe, ct))
            {
                ct.ThrowIfCancellationRequested();
                var le = maintenant();
                int? ligne = null;
                string? erreur = null;
                var aEcrire = new List<CourrielEchange>();
                await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
                {
                    try
                    {
                        // Un flux integre dont l'etat n'a pas pu etre note (panne entre les deux bases) n'est pas integre deux fois.
                        var nomFichier = await NomDuFichierAsync(commune, flux.Id, ct);
                        var geste = MessagesExtelia.Geste(baseGreffe, tx, le, numeros);
                        var famille = FamilleRpva.Toutes.FirstOrDefault(f => f.CodeEdi == code);
                        var doc = MessagesExtelia.Lire(flux.Flux ?? []);
                        ligne = famille is null ? await AccuseAsync(commune, geste, doc, nomFichier, greffe, code == CodeCompteRendu, flux.Reference ?? "", aEcrire, ct)
                            : await DejaIntegreAsync(geste, famille, nomFichier, ct)
                              ?? await IntegrerUnAsync(geste, famille, doc.DocumentElement!, flux, nomFichier, aDire, aEcrire, ct);
                        await tx.CommitAsync(ct);
                    }
                    catch (Exception e) when (e is SqlException or InvalidOperationException or XmlException or FormatException)
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        (ligne, erreur) = (null, e.Message);
                    }
                }
                await FluxEntrants.FinirFluxAsync(commune, flux.Id, erreur is null ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration, ligne, flux.Reference, erreur, le, ct);
                if (erreur is null) { integres++; courriels.AddRange(aEcrire); }
                else { erreurs++; aDire.Add($"{code}, flux entrant {flux.Id} : {erreur}"); }
            }
        return new BilanRpva(integres, erreurs, aDire) { Courriels = courriels };
    }

    private static async Task<string> NomDuFichierAsync(SqlConnection commune, int idFlux, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT f.Nom FROM edi.FluxEntrant AS x JOIN edi.FichierEntrant AS f ON f.Id = x.IdFichier WHERE x.Id = @id", commune);
        cmd.Parameters.AddWithValue("@id", idFlux);
        return await cmd.ExecuteScalarAsync(ct) as string ?? "";
    }

    private static async Task<int?> DejaIntegreAsync(GesteEnCours geste, FamilleRpva f, string nomFichier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT TOP (1) {f.Cle} FROM {f.Table} WITH (UPDLOCK, HOLDLOCK) WHERE {f.Prefixe}NOM_FICHIER_ORIGINE = @n", ct, new SqlParameter("@n", nomFichier));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    private static Task<int?> IntegrerUnAsync(GesteEnCours geste, FamilleRpva f, XmlNode demande, FluxEntrantAIntegrer flux, string nomFichier, List<string> aDire, List<CourrielEchange> courriels, CancellationToken ct)
        => f.TypeRecu switch
        {
            "DEENR" => EnrolementAsync(geste, demande, flux, nomFichier, courriels, ct),
            "DEINS" => InscriptionAsync(geste, demande, flux, nomFichier, courriels, ct),
            "DEREN" => RenvoiAsync(geste, demande, flux, nomFichier, aDire, courriels, ct),
            _ => ConclusionsAsync(geste, demande, flux, nomFichier, courriels, ct),
        };

    /// <summary>Le nom de l'avocat actif de ce CNBF (Mandataire.GetMandataireAbregeActifByCNBF : le plus recent) ; un avocat inconnu refuse la demande, au
    /// message de RIG v2 : le greffe le cree ou l'active, puis reintegre.</summary>
    private static async Task<string> AvocatAsync(GesteEnCours geste, string cnbf, string demande, string suite, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) MNDTR_CIVILITE, MNDTR_NOM FROM v2.MANDATAIRE WHERE MNDTR_ABREGE IS NOT NULL AND MNDTR_ACTIF = 1 AND MNDTR_NUMERO_CNBF = @c ORDER BY MNDTR_ID_MNDTR DESC
            """, ct, new SqlParameter("@c", cnbf));
        return cnbf.Length > 0 && await r.ReadAsync(ct) ? $"{r["MNDTR_CIVILITE"]} {r["MNDTR_NOM"]}"
            : throw new InvalidOperationException($"{demande} est arrivée et ne peut pas être traitée car le mandataire de cnbf {cnbf} n'existe pas. Créez ou activez le mandataire, puis réintégrez {suite}.");
    }

    /// <summary>RPJCEnrEdiEntrant.Integration : l'affaire « RPJC Enrôlement », sa demande CJUDINFOG qualifiee, la ligne DEMAT_RPJC_ENR et son flux, l'encaissement
    /// du paiement par carte. Le greffe accepte ou refuse ensuite dans « Consultation judiciaire ».</summary>
    private static async Task<int?> EnrolementAsync(GesteEnCours geste, XmlNode demande, FluxEntrantAIntegrer flux, string nomFichier, List<CourrielEchange> courriels, CancellationToken ct)
    {
        var (reference, cnbf) = (MessagesExtelia.Valeur(demande, "referenceDemande"), MessagesExtelia.Valeur(demande, "cnbfAvocatDemande"));
        await AvocatAsync(geste, cnbf, "Une demande d'enrôlement RPJC", "la demande d'enrôlement", ct);
        var cree = await MessagesExtelia.DemandeAsync(geste, Processus, "RPJC Enrôlement", $"Demande enrôlement RPJC {reference} cnbf : {cnbf}", "AUT", ct);
        var id = await geste.InsererAsync("v2.DEMAT_RPJC_ENR", "RPJCE_ID_RPJCE", new Dictionary<string, object?>
        {
            ["RPJCE_DATE_CREATION"] = geste.Maintenant, ["RPJCE_ETAT"] = EtatIntegre, ["RPJCE_REFERENCE_DEMANDE"] = reference, ["RPJCE_DATE_DEMANDE"] = MessagesExtelia.Date(demande, "dateHeureDemande"),
            ["RPJCE_CNBF_DEMANDE"] = cnbf, ["RPJCE_ID_DMND"] = cree.Id, ["RPJCE_NOM_FICHIER_ORIGINE"] = nomFichier, ["RPJCE_FLUX"] = flux.Flux,
        }, ct);
        if (demande.SelectSingleNode("paiement/paiementCarteBleue") is { } carte)
        {
            var montant = decimal.Parse(MessagesExtelia.Valeur(carte, "montantFormalite"), NumberStyles.Number, Francais);
            var (le, paiement) = (MessagesExtelia.Date(carte, "dateHeurePaiement"), MessagesExtelia.Valeur(carte, "referencePaiement"));
            await MessagesExtelia.EncaisserAsync(geste, cree, montant, (MessagesExtelia.Valeur(carte, "identitePayeur/nomPayeur") + " " + MessagesExtelia.Valeur(carte, "identitePayeur/prenomPayeur")).Trim(),
                $"paiement internet demande enrôlement RPVA : {le?.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)} - référence : {paiement}", "RPVA", paiement, le, ct);
        }
        await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
        {
            ["DSSDM_ID_DMND"] = cree.Id, ["DSSDM_CODE_SEQUENCEUR"] = SequenceurEnrolement, ["DSSDM_VALEUR_SEQUENCEUR"] = id.ToString(CultureInfo.InvariantCulture),
        }, ct);
        courriels.Add(CourrielsEchanges.Enrolement(flux.CodeGreffe, geste.Base.Database, cree.Numero, geste.Maintenant));
        return id;
    }

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>_GetDematRPJCInsFromXml et IntegrerRig (RPJCInsEdiEntrant.cs). Une inscription d'un avocat deja connu est rejetee d'office ; une modification d'un
    /// avocat inconnu n'est pas gardee (RIG v2 l'enregistre puis l'efface) : le flux est en erreur, a reintegrer.</summary>
    private static async Task<int?> InscriptionAsync(GesteEnCours geste, XmlNode demande, FluxEntrantAIntegrer flux, string nomFichier, List<CourrielEchange> courriels, CancellationToken ct)
    {
        var identite = demande.SelectSingleNode("identiteIntervenant") ?? throw new InvalidOperationException("Impossible de trouver la demande d'inscription : identiteIntervenant absent");
        var physique = identite.SelectSingleNode("intervenantPersonnePhysique");
        var qui = physique ?? identite.SelectSingleNode("intervenantPersonneMorale")
                  ?? throw new InvalidOperationException("Il n'y a ni personne physique ni personne morale dans la demande d'inscription.");
        var avocat = qui.SelectSingleNode("identification/identificationAvocat");
        var (cnbf, type) = (MessagesExtelia.Valeur(avocat, "numeroCnbf"), MessagesExtelia.Valeur(demande, "typeMiseAJour"));
        int connus;
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.MANDATAIRE WHERE MNDTR_NUMERO_CNBF = @c", ct, new SqlParameter("@c", cnbf))) { await r.ReadAsync(ct); connus = r.GetInt32(0); }
        var rejet = type switch
        {
            "I" => connus > 0 ? "Rejet automatique : Inscription impossible. Mandataire déjà existant avec le CNBF " + cnbf : null,
            "M" => connus > 0 ? null : throw new InvalidOperationException($"Une demande de modification d'un mandataire RPJC est arrivée et ne peut pas être traitée car le mandataire de cnbf {cnbf} n'existe pas. Créez ou activez le mandataire, puis réintégrez la demande de modification."),
            _ => $"Rejet automatique : Type de maj {type} non géré.",
        };
        string? Texte(XmlNode? n, string chemin, int longueur) => MessagesExtelia.Valeur(n, chemin) is { Length: > 0 } v ? FluxEntrants.Couper(v, longueur) : null;
        if (rejet is null) courriels.Add(CourrielsEchanges.Inscription(flux.CodeGreffe, geste.Base.Database, type, flux.Reference ?? "", geste.Maintenant));
        string?[] Trois(string nom, int longueur) => [.. identite.SelectNodes("coordonneesIntervenant/" + nom)!.Cast<XmlNode>().Take(3).Select(n => (string?)FluxEntrants.Couper(n.InnerText, longueur)), .. new string?[3]];
        var (telephones, fax, adresses) = (Trois("numeroTelephone", 30), Trois("numeroFax", 30), Trois("email", 80));
        return await geste.InsererAsync("v2.DEMAT_RPJC_INS", "RPJCI_ID_RPJCI", new Dictionary<string, object?>
        {
            ["RPJCI_DATE_CREATION"] = geste.Maintenant, ["RPJCI_ETAT"] = rejet is null ? EtatIntegre : EtatTraite, ["RPJCI_ETAT_TRAITEMENT_RIG"] = rejet is null ? null : "R",
            ["RPJCI_DATE_TRAITEMENT_RIG"] = rejet is null ? null : geste.Maintenant, ["RPJCI_MOTIF_TRAITEMENT_RIG"] = rejet,
            ["RPJCI_REFERENCE_DEMANDE"] = MessagesExtelia.Valeur(demande, "referenceDemande"), ["RPJCI_DATE_DEMANDE"] = MessagesExtelia.Date(demande, "dateHeureDemande"), ["RPJCI_TYPE_MAJ"] = type,
            ["RPJCI_NOM_FICHIER_ORIGINE"] = nomFichier, ["RPJCI_NUMERO_CNBF"] = avocat is null ? null : cnbf, ["RPJCI_NUMERO_CNBF_STRUCTURE"] = Texte(avocat, "numeroCnbfStructure", 6),
            ["RPJCI_TYPE_INTERVENANT"] = avocat is null ? null : "A", ["RPJCI_PP"] = physique is not null, ["RPJCI_NOM"] = Texte(physique, "nom", 50), ["RPJCI_PRENOM"] = Texte(physique, "prenom", 50),
            ["RPJCI_FORME_JURIDIQUE"] = physique is null ? Texte(qui, "formeJuridique", 10) : null, ["RPJCI_DENOMINATION"] = physique is null ? Texte(qui, "denomination", 200) : null,
            ["RPJCI_NUMERO_SIREN"] = Texte(qui, "numeroSiren", 9), ["RPJCI_TELEPHONE"] = telephones[0], ["RPJCI_TELEPHONE2"] = telephones[1], ["RPJCI_TELEPHONE3"] = telephones[2],
            ["RPJCI_FAX"] = fax[0], ["RPJCI_FAX2"] = fax[1], ["RPJCI_FAX3"] = fax[2], ["RPJCI_MAIL"] = adresses[0], ["RPJCI_MAIL2"] = adresses[1], ["RPJCI_MAIL3"] = adresses[2], ["RPJCI_FLUX"] = flux.Flux,
        }, ct);
    }

    /// <summary>RPJCRenEdiEntrant : la ligne DEMAT_RPJC_REN, puis la note d'audience de l'appel d'affaire vise (_MAJAppafFromXml).</summary>
    private static async Task<int?> RenvoiAsync(GesteEnCours geste, XmlNode demande, FluxEntrantAIntegrer flux, string nomFichier, List<string> aDire, List<CourrielEchange> courriels, CancellationToken ct)
    {
        string V(string chemin) => MessagesExtelia.Valeur(demande, chemin);
        var avocat = await AvocatAsync(geste, V("cnbfAvocatDemande"), "Une demande de renvoi RPJC", "la demande de renvoi", ct);
        var id = await geste.InsererAsync("v2.DEMAT_RPJC_REN", "RPJCR_ID_RPJCR", new Dictionary<string, object?>
        {
            ["RPJCR_DATE_CREATION"] = geste.Maintenant, ["RPJCR_ETAT"] = EtatIntegre, ["RPJCR_REFERENCE_DEMANDE"] = V("referenceDemande"), ["RPJCR_DATE_DEMANDE"] = MessagesExtelia.Date(demande, "dateHeureDemande"),
            ["RPJCR_CNBF_DEMANDE"] = V("cnbfAvocatDemande"), ["RPJCR_NUMERO_AFFAIRE"] = V("affaire/numeroAffaire"), ["RPJCR_NOM_FICHIER_ORIGINE"] = nomFichier, ["RPJCR_FLUX"] = flux.Flux,
            ["RPJCR_DATE_AUDIENCE_INITIALE"] = Jour(V("audienceInitiale/dateAudience")), ["RPJCR_DATE_RENVOI_DEMANDEE"] = Jour(V("audienceRenvoi/dateAudience")),
        }, ct);
        var (dit, ancienneNote) = await NoterAppelAsync(geste, demande, avocat, flux.CodeGreffe, id, courriels, ct);
        if (dit is not null) aDire.Add($"demande de renvoi RPJC {id} : {dit}");
        courriels.Add(CourrielsEchanges.Renvoi(flux.CodeGreffe, geste.Base.Database, id, ancienneNote, geste.Maintenant));
        return id;
    }

    private static DateTime Jour(string texte) => DateTime.Parse(texte, CultureInfo.InvariantCulture, DateTimeStyles.None);

    /// <summary>La note « Demande de renvoi infogreffe (...) » sur l'appel de l'audience initiale, a defaut sur le seul appel du meme jour ; ajoutee a la note
    /// existante, jamais deux fois. Rend ce qui est a dire au greffe quand aucun appel ne convient, et la note deja la.</summary>
    private static async Task<(string? Dit, string? AncienneNote)> NoterAppelAsync(GesteEnCours geste, XmlNode demande, string avocat, string greffe, int id, List<CourrielEchange> courriels, CancellationToken ct)
    {
        string V(string chemin) => MessagesExtelia.Valeur(demande, chemin);
        var affaire = V("affaire/numeroAffaire");
        var appels = new List<(int Id, int Audience, DateTime? Le, string? Note)>();
        await using (var r = await geste.LireAsync("""
            SELECT a.Id, a.IdAudience, u.DateAudience, a.NoteAudience FROM pcol.AppelAffaire AS a LEFT JOIN pcol.Audience AS u ON u.Id = a.IdAudience
            WHERE a.IdInstance = (SELECT TOP (1) INSTN_ID_INSTN FROM v2.INSTANCE WHERE INSTN_NUM_ROLE = @n ORDER BY INSTN_ID_INSTN) ORDER BY a.NumeroOrdre
            """, ct, new SqlParameter("@n", affaire)))
            while (await r.ReadAsync(ct)) appels.Add((r.GetInt32(0), r.GetInt32(1), r["DateAudience"] as DateTime?, r["NoteAudience"] as string));
        if (appels.Count == 0)
        {
            courriels.Add(CourrielsEchanges.RenvoiSansAppel(greffe, geste.Base.Database, id, affaire, geste.Maintenant));
            return ($"aucun appel d'affaire pour l'instance {affaire}, la note d'audience n'est pas posée", null);
        }

        var motif = V("motifRenvoi/libelleAutreMotif");
        if (V("motifRenvoi/codeMotifRenvoi") != "AUTRE")
            motif = await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) EXPCE_LIBELLE FROM v2.EXPERIAN_CORRESP_EDI WHERE EXPCE_CODE = @c AND EXPCE_TYPE = 'MOTIF_RENVOI'", ct,
                new SqlParameter("@c", V("motifRenvoi/codeMotifRenvoi"))) as string ?? "Impossible de récupérer le motif.";
        var (absente, le, heure, chambre) = ("Attention l'audience de renvoi n'existe pas - ", V("audienceRenvoi/dateAudience"), V("audienceRenvoi/heureAudience"), V("audienceRenvoi/chambreAudience"));
        if (int.TryParse(V("audienceRenvoi/numeroAudience"), NumberStyles.None, CultureInfo.InvariantCulture, out var renvoi))
            await using (var r = await geste.LireAsync("SELECT DateAudience, Heure, Chambre FROM pcol.Audience WHERE Id = @id", ct, new SqlParameter("@id", renvoi)))
                if (await r.ReadAsync(ct))
                    (absente, le, heure, chambre) = ("", (r["DateAudience"] as DateTime?)?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "", r["Heure"] as string ?? "", r["Chambre"] as string ?? "");
        var note = $"{absente}Demande de renvoi infogreffe ({motif}) à l'audience du {le} à {heure} à la chambre {chambre} faite par {avocat}";

        var vises = appels.Where(a => a.Audience.ToString(CultureInfo.InvariantCulture) == V("audienceInitiale/numeroAudience")).ToList();
        if (vises.Count == 0)
        {
            vises = [.. appels.Where(a => a.Le == Jour(V("audienceInitiale/dateAudience")).Date)];
            if (vises.Count != 1) return ($"l'instance {affaire} n'est pas appelée à l'audience initiale transmise, la note d'audience n'est pas posée : {note}", null);
            courriels.Add(CourrielsEchanges.RenvoiParDate(greffe, geste.Base.Database, id, affaire, V("audienceInitiale/numeroAudience"), geste.Maintenant));
        }
        foreach (var a in vises.Where(a => a.Note?.Contains(note, StringComparison.Ordinal) != true))
            await geste.EcrireAsync("UPDATE pcol.AppelAffaire SET NoteAudience = @n WHERE Id = @id", ct, new SqlParameter("@n", string.IsNullOrEmpty(a.Note) ? note : a.Note + "\r\n" + note), new SqlParameter("@id", a.Id));
        return (null, vises[^1].Note);
    }

    /// <summary>RPJCTrCncEdiEntrant : la ligne DEMAT_RPJC_TRCNC, rejetee d'office si l'affaire n'est pas au greffe. Les pieces restent sur le flux recu.</summary>
    private static async Task<int?> ConclusionsAsync(GesteEnCours geste, XmlNode demande, FluxEntrantAIntegrer flux, string nomFichier, List<CourrielEchange> courriels, CancellationToken ct)
    {
        string V(string chemin) => MessagesExtelia.Valeur(demande, chemin);
        await AvocatAsync(geste, V("cnbfAvocatTransmission"), "Une demande de transmission de conclusions RPJC", "la demande de transmission de conclusions", ct);
        var affaire = V("affaire/numeroAffaire");
        var connue = await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) 1 FROM v2.INSTANCE WHERE INSTN_NUM_ROLE = @n", ct, new SqlParameter("@n", affaire)) is not null;
        var rejet = connue ? null : $"Rejet automatique : Aucune instance de numéro {affaire} n'existe dans notre base de donnée.";
        var id = await geste.InsererAsync("v2.DEMAT_RPJC_TRCNC", "RPJCC_ID_RPJCC", new Dictionary<string, object?>
        {
            ["RPJCC_DATE_CREATION"] = geste.Maintenant, ["RPJCC_ETAT"] = connue ? EtatIntegre : EtatTraite, ["RPJCC_ETAT_TRAITEMENT_RIG"] = connue ? null : "R",
            ["RPJCC_DATE_TRAITEMENT_RIG"] = connue ? null : geste.Maintenant, ["RPJCC_MOTIF_TRAITEMENT_RIG"] = rejet,
            ["RPJCC_REFERENCE_TRANSMISSION"] = V("referenceTransmission"), ["RPJCC_DATE_TRANSMISSION"] = MessagesExtelia.Date(demande, "dateHeureTransmission"), ["RPJCC_NOM_FICHIER_ORIGINE"] = nomFichier,
            ["RPJCC_CNBF_TRANSMISSION"] = V("cnbfAvocatTransmission"), ["RPJCC_NUMERO_AFFAIRE"] = affaire, ["RPJCC_TYPE_DOCUMENT"] = V("documentParPartieRepresentee[1]/pieceJointe[1]/codeTypePieceJointe"),
            ["RPJCC_NB_PIECES"] = connue ? flux.Pieces.Count : null, ["RPJCC_FLUX"] = flux.Flux,
        }, ct);
        courriels.Add(CourrielsEchanges.Conclusions(flux.CodeGreffe, geste.Base.Database, id, rejet, geste.Maintenant));
        return id;
    }

    // ================================================================================================= 4. LES ACCUSES DE LA PLATEFORME

    /// <summary>L'accuse de reception (renvois seulement) et le compte rendu de traitement, appliques a chaque demande du fichier envoye.</summary>
    private static async Task<int?> AccuseAsync(SqlConnection commune, GesteEnCours geste, XmlDocument doc, string nomAccuse, string greffe, bool compteRendu, string envoye,
                                                List<CourrielEchange> courriels, CancellationToken ct)
    {
        var type = MessagesExtelia.Decoder(envoye)?.Type;
        var f = FamilleRpva.Toutes.FirstOrDefault(x => x.TypeReponse == type) ?? throw new InvalidOperationException($"{nomAccuse} : aucun échange n'envoie de fichier « {envoye} »");
        var lignes = new List<int>();
        await using (var cmd = new SqlCommand("""
            SELECT x.RigId FROM edi.FluxSortant AS x JOIN edi.FichierSortant AS s ON s.Id = x.IdFichier WHERE s.CodeEdi = @edi AND s.Nom = @n AND x.CodeGreffe = @g ORDER BY x.Id
            """, commune))
        {
            cmd.Parameters.AddWithValue("@edi", f.CodeEdi);
            cmd.Parameters.AddWithValue("@n", envoye);
            cmd.Parameters.AddWithValue("@g", greffe);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) lignes.Add(r.GetInt32(0));
        }
        if (lignes.Count == 0) throw new InvalidOperationException($"{nomAccuse} : le fichier « {envoye} » n'a pas été préparé par la V3 pour ce greffe");
        if (!compteRendu && f != FamilleRpva.Renvoi) return lignes[0];   // RPJCAREdiEntrant : seul le renvoi garde la date de l'accuse.

        // La date : celle de l'accuse recu (FICENT_DATE_CREATION), ou celle que la plateforme donne pour un renvoi.
        DateTime? le = f == FamilleRpva.Renvoi ? MessagesExtelia.Date(doc.DocumentElement, "dateHeureFichierRecu") : geste.Maintenant;
        var colonneDate = f == FamilleRpva.Conclusions ? "DATE_RECEPTION_EXTELIA_AI" : compteRendu ? "DATE_RECEPTION_EXTELIA_CT" : "DATE_RECEPTION_EXTELIA_AR";
        var valide = MessagesExtelia.Valeur(doc.DocumentElement, "etatTraitementFichier") == "TC";
        foreach (var id in lignes)
        {
            var ecrites = await geste.EcrireAsync($"UPDATE {f.Table} SET {f.Prefixe}{colonneDate} = @le WHERE {f.Cle} = @id", ct, new SqlParameter("@le", (object?)le ?? DBNull.Value), new SqlParameter("@id", id));
            if (ecrites == 0) throw new InvalidOperationException($"Impossible de trouver la demande RPJC d'id {id} sur le greffe {greffe}");
            if (compteRendu)
                await geste.EcrireAsync($"UPDATE {f.Table} SET {f.Prefixe}ETAT = @etat, {f.Prefixe}{(f == FamilleRpva.Conclusions ? "MOTIF_REJET_EXTELIA_AI" : "MOTIF_REJET_EXTELIA_CT")} = ISNULL(@motif, {f.Prefixe}{(f == FamilleRpva.Conclusions ? "MOTIF_REJET_EXTELIA_AI" : "MOTIF_REJET_EXTELIA_CT")}) WHERE {f.Cle} = @id",
                    ct, new SqlParameter("@etat", valide ? EtatValide : EtatRejete), new SqlParameter("@motif", SqlDbType.NVarChar, -1) { Value = valide ? DBNull.Value : Erreurs(doc) }, new SqlParameter("@id", id));
            if (compteRendu && !valide) courriels.Add(CourrielsEchanges.RejetPlateforme(f, greffe, geste.Base.Database, id, Erreurs(doc), geste.Maintenant));
        }
        return lignes[0];
    }

    /// <summary>RecupErreurs : « fichier : code - libelle; code - libelle », une ligne par fichier.</summary>
    private static string Erreurs(XmlDocument doc)
        => string.Join("\r\n", doc.DocumentElement!.SelectNodes("fichierEnErreur")!.Cast<XmlNode>().Select(f => MessagesExtelia.Valeur(f, "nomFichier") + " : "
            + string.Concat(f.SelectNodes("indexEnErreur")!.Cast<XmlNode>().Select(i => string.Join("; ", i.SelectNodes("erreur")!.Cast<XmlNode>()
                .Select(e => MessagesExtelia.Valeur(e, "codeErreur") + " - " + MessagesExtelia.Valeur(e, "libelleErreur")))))));

    // ================================================================================================= 3. REPONDRE

    public static async Task<bool> ReponsesDuesAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM v2.DEMAT_RPJC_ENR WHERE RPJCE_ETAT = '2') OR EXISTS (SELECT 1 FROM v2.DEMAT_RPJC_INS WHERE RPJCI_ETAT = '2')
                     OR EXISTS (SELECT 1 FROM v2.DEMAT_RPJC_REN WHERE RPJCR_ETAT = '2') OR EXISTS (SELECT 1 FROM v2.DEMAT_RPJC_TRCNC WHERE RPJCC_ETAT = '2') THEN 1 ELSE 0 END
            """, baseGreffe);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>Prepare la reponse de chaque demande traitee par le greffe : ExtraireRig puis ConstruireFichier, un fichier par reponse, depose et NON ENVOYE.</summary>
    public static async Task<IReadOnlyList<FichierRpva>> RepondreAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, SqlConnection baseGreffe, string greffe,
        ReglagesRpva reglages, string dossierSortie, Func<DateTime> maintenant, CancellationToken ct)
    {
        var codes = reglages.Greffes.TryGetValue(greffe, out var c) ? c : throw new InvalidOperationException($"Le greffe {greffe} n'a pas ses codes Extelia (Echanges:Rpva:{greffe}:CodeClient, CodeAbonne).");
        var fichiers = new List<FichierRpva>();
        foreach (var f in FamilleRpva.Toutes)
        {
            var ids = new List<int>();
            await using (var cmd = new SqlCommand($"SELECT {f.Cle} FROM {f.Table} WHERE {f.Prefixe}ETAT = '{EtatTraite}' ORDER BY {f.Cle}", baseGreffe))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
            foreach (var id in ids)
            {
                ct.ThrowIfCancellationRequested();
                fichiers.Add(await RepondreAUneAsync(commune, ouvrirCommune, baseGreffe, greffe, f, id, codes, reglages, dossierSortie, maintenant(), ct));
            }
        }
        return fichiers;
    }

    private static async Task<FichierRpva> RepondreAUneAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, SqlConnection baseGreffe, string greffe, FamilleRpva f,
        int id, GreffeInfogreffe codes, ReglagesRpva reglages, string dossierSortie, DateTime le, CancellationToken ct)
    {
        var chrono = await NumeroEnvoiAsync(commune, f, id, ct);
        XmlDocument? doc = null;
        string? erreur;
        string reference = "";
        try
        {
            (doc, reference) = await ComposerAsync(baseGreffe, greffe, f, id, codes, reglages, le, chrono, ct);
            erreur = MessagesExtelia.Valider(MessagesExtelia.Ecrire(doc), Path.Combine(reglages.DossierSchemas, f.SchemaReponse)) is { } invalide ? "Erreur de parsing du xml : " + invalide : null;
        }
        catch (InvalidOperationException e) { erreur = $"Erreur métier lors de la création du xml de la demat RPJC d'id {id} : {e.Message}"; }
        var octets = doc is null ? null : MessagesExtelia.Ecrire(doc);
        var numero = erreur is null ? await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, f.CodeNumTransmission, greffe, ct) : 0;
        var nom = erreur is null ? DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, le, f.TypeReponse, -1, ReglagesRpva.Plateforme, "xml") : null;
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        var idFlux = await FluxSortants.EcrireAsync(commune, tx, f.CodeEdi, greffe, id, erreur is null ? EtatsFluxSortant.Extrait : EtatsFluxSortant.ErreurExtraction, octets, "XML",
            FluxEntrants.Couper(reference, FluxEntrants.LongueurReference), erreur, le, ct);
        int? idFichier = null;
        string? chemin = null;
        if (nom is not null)
        {
            idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, f.CodeEdi, "XML", reglages.IdfCft, le, ct);
            Directory.CreateDirectory(dossierSortie);
            chemin = Path.Combine(dossierSortie, nom);
            await FluxSortants.FinirFichierAsync(commune, tx, idFichier.Value, nom, octets!, chemin, [idFlux], le, ct);
            await File.WriteAllBytesAsync(chemin, octets!, ct);
        }
        // L'etat du greffe avant la validation de la base commune : une panne ici ne laisse ni fichier inscrit ni demande « envoyee » ; un fichier depose est reecrit.
        await using (var maj = new SqlCommand($"UPDATE {f.Table} SET {f.Prefixe}ETAT = @e WHERE {f.Cle} = @id AND {f.Prefixe}ETAT = '{EtatTraite}'", baseGreffe))
        {
            maj.Parameters.AddWithValue("@e", erreur is null ? EtatEnvoye : EtatErreurEnvoi);
            maj.Parameters.AddWithValue("@id", id);
            await maj.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return new FichierRpva(id, idFlux, idFichier, nom, chemin, erreur);
    }

    /// <summary>« numeroEnvoi » : les envois deja faits pour cette ligne, plus un. RIG v2 compte ceux de DEMAT_RPJC_ENR aussi pour une INSCRIPTION
    /// (RPJCInsEdiSortant.cs : copier-coller de la requete) ; la V3 l'ecrit a l'identique, la plateforme ne s'en sert que comme chrono.</summary>
    private static async Task<int> NumeroEnvoiAsync(SqlConnection commune, FamilleRpva f, int id, CancellationToken ct)
    {
        if (f == FamilleRpva.Conclusions) return 0;
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM edi.FluxSortant WHERE CodeEdi = @edi AND IdFichier IS NOT NULL AND RigId = @id", commune);
        cmd.Parameters.AddWithValue("@edi", f == FamilleRpva.Renvoi ? f.CodeEdi : FamilleRpva.Enrolement.CodeEdi);
        cmd.Parameters.AddWithValue("@id", id);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) + 1;
    }

    /// <summary>« Il n'y a pas de date » de RIG v2 (DBDateTime.ValeurNull) : ce que son XML porte quand la colonne est vide.</summary>
    private static readonly DateTime DateVide = new(1800, 1, 1);

    /// <summary>Le XML de la reponse d'une demande : RPJCEnrXmlSortant, RPJCInsXmlSortant, RPJCRenXmlSortant, RPJCTrCncXmlSortant. Aucune ecriture.</summary>
    internal static async Task<(XmlDocument Document, string Reference)> ComposerAsync(SqlConnection baseGreffe, string greffe, FamilleRpva f, int id, GreffeInfogreffe codes, ReglagesRpva reglages,
        DateTime le, int numeroEnvoi, CancellationToken ct)
    {
        var l = await LigneAsync(baseGreffe, $"SELECT * FROM {f.Table} WHERE {f.Cle} = @p", id, ct) ?? throw new InvalidOperationException($"Impossible de charger la demat RPJC d'id {id} sur le greffe {greffe}");
        string T(string colonne) => Texte(l, f.Prefixe + colonne);
        DateTime D(string colonne) => l[f.Prefixe + colonne] as DateTime? ?? DateVide;
        var doc = MessagesExtelia.Creer(f.RacineReponse, f.SchemaReponse);
        var racine = doc.DocumentElement!;
        MessagesExtelia.Ajouter(racine, "version", f.VersionReponse);
        MessagesExtelia.Ajouter(racine, "emetteur", codes.CodeClient + codes.CodeAbonne);
        MessagesExtelia.Ajouter(racine, "destinataire", reglages.Destinataire);
        MessagesExtelia.Ajouter(racine, "dateHeureGenerationXml", le);
        // Le commentaire, toujours vide : ecrit vide par l'inscription et le renvoi, omis par les deux autres.
        if (f == FamilleRpva.Inscription || f == FamilleRpva.Renvoi) MessagesExtelia.Ajouter(racine, "commentaire", "");
        var etat = T("ETAT_TRAITEMENT_RIG");

        if (f == FamilleRpva.Conclusions)
        {
            var accuse = MessagesExtelia.Noeud(racine, "accuseIntegrationConclusions");
            MessagesExtelia.Ajouter(accuse, "referenceTransmission", T("REFERENCE_TRANSMISSION"));
            MessagesExtelia.Ajouter(accuse, "cnbfAvocatTransmission", T("CNBF_TRANSMISSION"));
            MessagesExtelia.Ajouter(accuse, "dateHeureTraitementGreffe", D("DATE_TRAITEMENT_RIG"));
            var affaire = MessagesExtelia.Noeud(accuse, "affaire");
            MessagesExtelia.Ajouter(affaire, "codeGreffe", greffe);
            MessagesExtelia.Ajouter(affaire, "numeroAffaire", T("NUMERO_AFFAIRE"));
            MessagesExtelia.Ajouter(accuse, "conclusionsIntegrees", etat switch { "A" => "O", "R" => "N", _ => "ERR" });
            MessagesExtelia.Ajouter(accuse, "commentaireIntegration", FluxEntrants.Couper(T("MOTIF_TRAITEMENT_RIG"), 300));
            return (doc, T("REFERENCE_TRANSMISSION") + " " + T("CNBF_TRANSMISSION"));
        }

        var demande = MessagesExtelia.Noeud(racine, f.Noeud);
        MessagesExtelia.Ajouter(demande, "referenceDemande", T("REFERENCE_DEMANDE"));
        MessagesExtelia.Ajouter(demande, "dateHeureDemande", D("DATE_DEMANDE"));
        string reference;
        if (f == FamilleRpva.Inscription)
        {
            var intervenant = MessagesExtelia.Noeud(demande, "identificationIntervenantDemande");
            var structure = T("NUMERO_CNBF_STRUCTURE");
            if (T("TYPE_INTERVENANT") == "A")
            {
                var avocat = MessagesExtelia.Noeud(intervenant, "identificationAvocat");
                MessagesExtelia.Ajouter(avocat, "numeroCnbf", T("NUMERO_CNBF"));
                if (structure.Length > 0) MessagesExtelia.Ajouter(avocat, "numeroCnbfStructure", structure);
            }
            MessagesExtelia.Ajouter(demande, "typeMiseAJour", T("TYPE_MAJ"));
            var nom = l["RPJCI_PP"] is true ? (T("NOM") + " " + T("PRENOM")).TrimEnd() : T("DENOMINATION");
            reference = $"{nom} {T("NUMERO_CNBF")}{(structure.Length > 0 ? $"(Struct {structure})" : "")}";
        }
        else
        {
            MessagesExtelia.Ajouter(demande, "cnbfAvocatDemande", T("CNBF_DEMANDE"));
            reference = $"{T(f == FamilleRpva.Renvoi ? "NUMERO_AFFAIRE" : "REFERENCE_DEMANDE")} {T("CNBF_DEMANDE")}";
        }
        MessagesExtelia.Ajouter(demande, "nomFichierOrigine", T("NOM_FICHIER_ORIGINE"));

        var reponse = MessagesExtelia.Noeud(racine, "reponseGreffe");
        MessagesExtelia.Ajouter(reponse, "numeroEnvoi", numeroEnvoi.ToString(CultureInfo.InvariantCulture));
        MessagesExtelia.Ajouter(reponse, "codeGreffe", greffe);
        MessagesExtelia.Ajouter(reponse, "dateHeureReponseGreffe", D("DATE_TRAITEMENT_RIG"));
        MessagesExtelia.Ajouter(reponse, "statutReponseGreffe", etat);
        if (f == FamilleRpva.Inscription)
        {
            if (T("MOTIF_TRAITEMENT_RIG") is { Length: > 0 } motif) MessagesExtelia.Ajouter(reponse, "observationGreffe", motif);
        }
        else if (etat == "A") await AccepteeAsync(baseGreffe, f, l, MessagesExtelia.Noeud(reponse, "demandeAcceptee"), ct);
        else if (etat == "R")
        {
            var refus = MessagesExtelia.Noeud(reponse, "demandeRefusee");
            var renvoi = f == FamilleRpva.Renvoi;
            MessagesExtelia.Ajouter(refus, "codeMotifRefus", T(renvoi ? "CODE_REJET_RIG" : "TYPE_REJET_RIG"));
            if (renvoi || T("MOTIF_REJET_RIG").Length > 0) MessagesExtelia.Ajouter(refus, "observationGreffe", T("MOTIF_REJET_RIG"));
            if (renvoi) MessagesExtelia.Ajouter(refus, "dateHeureComplementaire", D("DATE_PRONONCE_REJET_RIG"));
        }
        return (doc, reference);
    }

    /// <summary>« demandeAcceptee » : l'affaire et son audience -- le dernier appel de l'affaire creee pour un enrolement, l'audience choisie pour un renvoi.</summary>
    private static async Task AccepteeAsync(SqlConnection baseGreffe, FamilleRpva f, Dictionary<string, object?> l, XmlElement acceptee, CancellationToken ct)
    {
        const string audience = "u.Id, u.EstAudience, u.DateAudience, u.Heure, u.Chambre, u.Cabinet, u.Section";
        if (f == FamilleRpva.Enrolement)
        {
            var a = await LigneAsync(baseGreffe, $"""
                SELECT TOP (1) i.INSTN_NUM_ROLE, a.HeureAppel, {audience} FROM v2.INSTANCE AS i LEFT JOIN pcol.AppelAffaire AS a ON a.IdInstance = i.INSTN_ID_INSTN LEFT JOIN pcol.Audience AS u ON u.Id = a.IdAudience
                WHERE i.INSTN_ID_INSTN = @p ORDER BY a.NumeroOrdre DESC
                """, l["RPJCE_ID_INSTN"], ct) ?? throw new InvalidOperationException("l'instance de l'enrôlement accepté est introuvable");
            if (a["Id"] is not int id) throw new InvalidOperationException($"Il n'y a aucun appel d'affaire pour l'instance : {Texte(a, "INSTN_NUM_ROLE")}");
            MessagesExtelia.Ajouter(acceptee, "numeroAffaire", Texte(a, "INSTN_NUM_ROLE"));
            Audience(id.ToString("D10", CultureInfo.InvariantCulture), a, Texte(a, "HeureAppel"), Texte(a, "Chambre"), "");
            return;
        }
        if (l["RPJCR_ID_AUDIENCE_CHOISIE"] is not int choisie) throw new InvalidOperationException("Il n'y a aucune audience choisie");
        var u = await LigneAsync(baseGreffe, $"""
            SELECT {audience}, (SELECT CASE WHEN COUNT(*) = 1 THEN MAX(p.HeureAppel) END FROM pcol.AppelAffaire AS p JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = p.IdInstance
                WHERE p.IdAudience = u.Id AND i.INSTN_NUM_ROLE = @r) AS HeureAppel FROM pcol.Audience AS u WHERE u.Id = @p
            """, choisie, ct, new SqlParameter("@r", l["RPJCR_NUMERO_AFFAIRE"] ?? DBNull.Value)) ?? throw new InvalidOperationException($"l'audience choisie {choisie} est introuvable");
        MessagesExtelia.Ajouter(acceptee, "numeroAffaire", Texte(l, "RPJCR_NUMERO_AFFAIRE"));
        var cabinet = Texte(u, "Cabinet");
        Audience(choisie.ToString(CultureInfo.InvariantCulture), u, Texte(u, "HeureAppel") is { } h && h != Texte(u, "Heure") ? h : "",
            u["EstAudience"] is true ? Texte(u, "Chambre") : cabinet.Length > 5 ? "CJ" : cabinet, Texte(u, "Section"));

        void Audience(string numero, Dictionary<string, object?> a, string convocation, string chambre, string section)
        {
            var n = MessagesExtelia.Noeud(acceptee, "audience");
            MessagesExtelia.Ajouter(n, "numeroAudience", numero);
            MessagesExtelia.Ajouter(n, "dateAudience", (a["DateAudience"] as DateTime? ?? DateVide).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            MessagesExtelia.Ajouter(n, "heureAudience", Texte(a, "Heure"));
            if (convocation.Length > 0) MessagesExtelia.Ajouter(n, "heureConvocation", convocation);
            MessagesExtelia.Ajouter(n, "chambreAudience", chambre);
            if (section.Length > 0) MessagesExtelia.Ajouter(n, "sectionAudience", section);
        }
    }

    private static string Texte(Dictionary<string, object?> ligne, string colonne) => ligne[colonne] as string ?? "";

    private static async Task<Dictionary<string, object?>?> LigneAsync(SqlConnection cn, string sql, object? p, CancellationToken ct, params SqlParameter[] autres)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@p", p ?? DBNull.Value);
        cmd.Parameters.AddRange(autres);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        return ligne;
    }
}

/// <summary>
/// LES ECHANGES AVEC LES AVOCATS AU FIL DE LA JOURNEE (RIG v2 : l'automate EDI, toutes les dix minutes). ETEINT PAR DEFAUT (« Echanges:Rpva:Greffes » vide).
/// A remplir pour l'allumer, depuis la base EDI de RIG v2 : Greffes, DossierReception, DossierSchemas (les rpjc_*.xsd), Destinataire (EXTELIA_PLATEFORME_TYPE),
/// IdfCft, et par greffe « 3801:CodeClient », « 3801:CodeAbonne » (CODE_GREFFE).
/// </summary>
public sealed class EchangeAvocats(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration,
                                   ILogger<EchangeAvocats> log, Courriels.ServiceCourriels? courriels = null)
    : EchangeJudiciaire(catalogue, commune, numeros, journal, supervision, configuration, log, courriels)
{
    public const string NomTraitement = "echanges-avocats";

    public override string Nom => NomTraitement;
    protected override string Section => "Rpva";

    protected override IReadOnlyDictionary<string, TypeFichierInfogreffe> Accuses
        => FamilleRpva.Toutes.ToDictionary(f => f.CodeEdi, _ => new TypeFichierInfogreffe("DEMAT_RPJC_AR", "ARFIC", "RPJC", "ARFICRPJC", Exige("Destinataire")));

    private ReglagesRpva Reglages() => new(Exige("Destinataire"), Reglage("IdfCft"), Exige("DossierSchemas"), CodesGreffes());

    protected override bool EstDuGreffe(string nomFichier, string greffe)
        => MessagesExtelia.Decoder(nomFichier) is not { } n || (MessagesExtelia.Greffe(n, CodesGreffes()) is not { } g || string.Equals(g, greffe, StringComparison.OrdinalIgnoreCase));

    protected override Task<bool> AIntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => AvocatsRpva.FluxAIntegrerAsync(commune, greffe, ct);
    protected override Task<bool> APreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => AvocatsRpva.ReponsesDuesAsync(baseGreffe, ct);

    protected override Task<string?> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] contenu, string chemin, CancellationToken ct)
        => AvocatsRpva.RecevoirAsync(commune, Reglages(), nom, contenu, chemin, DateTime.Now, ct);

    protected override async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var bilan = await AvocatsRpva.IntegrerAsync(commune, baseGreffe, greffe, Numeros, () => DateTime.Now, ct);
        if (bilan.Integres > 0) Log.LogInformation("Avocats, greffe {Greffe} : {Integres} demandes et accusés intégrés", greffe, bilan.Integres);
        return [.. bilan.ADire, .. await EcrireAuxGreffesAsync(greffe, bilan.Courriels, ct)];
    }

    protected override async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var fichiers = await AvocatsRpva.RepondreAsync(commune, Commune.OuvrirAsync, baseGreffe, greffe, Reglages(), DossierSortie, () => DateTime.Now, ct);
        foreach (var f in fichiers.Where(f => f.Chemin is not null)) Log.LogInformation("Avocats : {Nom} construit, déposé dans {Chemin}, non envoyé", f.Nom, f.Chemin);
        return [.. fichiers.Where(f => f.Erreur is not null).Select(f => f.Erreur!)];
    }
}

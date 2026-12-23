using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES COMMANDES DE DOCUMENTS D'INFOGREFFE (EDI CMD_WEB), RECUES ET SERVIES PAR LA V3 SEULE (lot 20 du plan-9ec7f16d, 23/12/2026).
//
// RIG v2 (Edi\DLL\EdiMetier\EdiCmdWeb, branche Development, commit 12294d4f7 du 17/11/2026 ; mode d'emploi : son
// Documentation\reference\70-edi-integrations\commandes-web-bascule-v3.md) :
//   1. TRAITER (CmdWebEdiEntrant.TraiterFichierNew) : un fichier COWE_DEMANDE_COMMANDE vise UN greffe, lu dans son nom Extelia ; un flux
//      par document commande ;
//   2. INTEGRER (IntegrerRigNew), selon le produit :
//      - etats d'endettement, faillite, non-opposition (familles 2, 5, 11, 12, 13) : une demande CMD_WEB OUVERTE et une ligne COMMANDE_WEB
//        « a traiter », sans edition ; l'ecran Commandes web, ou son automate, decide ;
//      - Kbis, actes, bilans : une demande CMD_WEB CLOSE et ses deux editions, le recapitulatif CMDWEB_1_IMP et le document
//        (KBISEDIT_1_PDF, CMDACTE_1_PDF, CMDBILAN_1_PDF), dans la file AMITEL. Un acte sans image attend : la commande est notee dessus ;
//      - jugements et ordonnances : une demande close et deux editions, le bordereau BORDEREAU_RIG et le rapport ;
//      - AUCUNE facture : 0 sur les 26 941 demandes nees sans agent dans RIG_DEV depuis 2025 (Infogreffe encaisse).
//   3. REPONDRE (CmdWebReponseEdiSortant) : OK tout de suite pour une demande close ; pour COMMANDE_WEB, OK une fois validee, KO et son motif
//      trois jours apres le rejet ; puis un fichier COWE_REPONSE_COMMANDE par paquet.
//
// CE QUE LA V3 FAIT DE PLUS : une commande illisible est mise de cote (son flux en erreur, dit au journal) sans perdre les autres du fichier ;
// un fichier ou une commande deja recus ne creent rien. CE QU'ELLE NE FAIT PAS : aller chercher les fichiers, ni rien ENVOYER : la reponse
// construite et les plis (InfogreffePlis.cs) sont deposes dans le dossier de sortie, porte fermee. Les courriels d'alerte de RIG v2 a Amitel (acte sans image) ne partent pas :
// l'ecran « pièces non numérisées en attente de commande web » les montre.
// Banc : tests\CommandesWebCheck\BaseReceptionInfogreffe.cs.
// ============================================================

/// <summary>Un greffe pour Extelia : ses codes client et abonne (dans le nom des fichiers) et son code greffe Extelia (CODE_GREFFE de la base EDI de RIG v2).</summary>
public sealed record GreffeInfogreffe(string CodeClient, string CodeAbonne, string CodeGreffeExtelia);

/// <summary>Les reglages de l'EDI sortant CMD_WEB (EDI_SORTANT, EXTELIA_FICHIER_TYPE, EXTELIA_PLATEFORME_TYPE de la base EDI de RIG v2) et les greffes.</summary>
public sealed record ReglagesInfogreffe(string CodeNumTransmission, string TypeFichier, string Plateforme, string Version, string CodeDestinataire,
                                        string? IdfCft, IReadOnlyDictionary<string, GreffeInfogreffe> Greffes);

/// <summary>Un fichier recu : son inscription, ses flux, ce qui est mis de cote (illisible), et s'il etait deja recu (rien n'est alors inscrit).</summary>
public sealed record BilanFichierInfogreffe(string Fichier, int? IdFichier, int Flux, IReadOnlyList<string> MisDeCote, bool DejaRecu, string? Erreur);

/// <summary>Une integration : les commandes deposees dans COMMANDE_WEB, celles servies (demande close), les deja recues, celles qui attendent une image.</summary>
public sealed record BilanCommandesInfogreffe(string Greffe, int AIntegrer, int Deposees, int Servies, int DejaRecues, int EnAttente, IReadOnlyList<string> Erreurs);

public sealed record FichierReponseInfogreffe(int Id, string Nom, int Reponses, string? Chemin);

public static class CommandesInfogreffe
{
    public const string CodeEdi = "CMD_WEB", Processus = "CMD_WEB";

    /// <summary>L'agent des editions et des demandes (AmiEnvironment.UserName = « amiservice », EdiTraitementCommande.cs:111).</summary>
    public const string AgentEdi = "amiservice";

    /// <summary>« 00000000 » : une commande du site du greffe, qui n'attend aucune reponse (IsSiteLocal, :36-50).</summary>
    private const string EmetteurSiteLocal = "<emetteur>00000000</emetteur>";

    /// <summary>NbJoursAvantRejet : le greffe a trois jours pour revenir sur un rejet avant que le KO parte.</summary>
    public const int JoursAvantRejet = 3;

    /// <summary>MAX_PAQUET_FLUX_SORTANTS (EdiTools\EdiSortant.cs).</summary>
    public const int Paquet = 100;

    /// <summary>Le nom d'un fichier Extelia (ExteliaFichier.cs:92) : client, abonne, transmission, date, heure, type, sequence, plateforme.</summary>
    private static readonly Regex NomExtelia = new(@"^C(\d{4})A(\d{4})L?(\d{6})?D(\d{8})H(\d{6})L?(\d*)?T?([a-zA-Z]{5})?S?(\d{3})?P?([a-zA-Z0-9]{3,4})?\.(.*)$", RegexOptions.CultureInvariant);

    /// <summary>Le greffe d'un fichier, lu dans son nom ; null si le nom ne se decode pas ou si aucun greffe declare n'a ces codes.</summary>
    public static string? GreffeDuFichier(string nom, IReadOnlyDictionary<string, GreffeInfogreffe> greffes)
        => NomExtelia.Match(nom) is { Success: true } m
            ? greffes.FirstOrDefault(g => g.Value.CodeClient == m.Groups[1].Value && g.Value.CodeAbonne == m.Groups[2].Value).Key : null;

    // ================================================================================================= 1. RECEVOIR

    /// <summary>
    /// Inscrit un fichier de commandes du greffe et ses flux, un par document commande (TraiterFichierNew), dans une transaction de la base
    /// commune. Un contenu deja recu n'est pas inscrit une seconde fois. Une commande illisible devient un flux en erreur qui garde son texte
    /// recu ; un fichier qui n'est pas du XML de commandes est inscrit en erreur, sans flux.
    /// </summary>
    public static async Task<BilanFichierInfogreffe> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] contenu, string? origine,
                                                                   DateTime maintenant, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        // Deux passages du meme fichier l'un apres l'autre, jamais en meme temps : le second lit ce que le premier a inscrit.
        await using (var verrou = new SqlCommand("""
            DECLARE @r int; EXEC @r = sp_getapplock @Resource = N'edi.CMD_WEB', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 60000;
            IF @r < 0 THROW 50000, 'Une autre réception des commandes Infogreffe est en cours.', 1;
            """, commune, tx)) await verrou.ExecuteNonQueryAsync(ct);
        await using (var deja = new SqlCommand("""
            SELECT TOP (1) Id FROM edi.FichierEntrant WHERE CodeEdi = @edi AND Etat = @traite AND DATALENGTH(Contenu) = DATALENGTH(@c) AND Contenu = @c ORDER BY Id
            """, commune, tx))
        {
            deja.Parameters.AddWithValue("@edi", CodeEdi);
            deja.Parameters.AddWithValue("@traite", EtatsFichierEntrant.Traite);
            deja.Parameters.Add(new SqlParameter("@c", SqlDbType.VarBinary, -1) { Value = contenu });
            if (await deja.ExecuteScalarAsync(ct) is int id) return new BilanFichierInfogreffe(nom, id, 0, [], true, null);
        }

        XDocument? document = null;
        string? erreur = null;
        try
        {
            using var lecteur = XmlReader.Create(new MemoryStream(contenu), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            document = XDocument.Load(lecteur);
            if (document.Root!.Name.LocalName != "COWE_DEMANDE_COMMANDE") erreur = $"la racine « {document.Root.Name.LocalName} » n'est pas COWE_DEMANDE_COMMANDE";
        }
        catch (XmlException e) { erreur = e.Message; }
        if (erreur is not null) erreur = $"Erreur de chargement du xml du fichier entrant {nom} : {erreur}";

        var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, CodeEdi, nom, "XML", contenu, EtatsFichierEntrant.Recu, maintenant, origine, null, null, ct);
        var (flux, cotes) = (0, new List<string>());
        if (erreur is null)
            foreach (var element in document!.Root!.Elements("documentParGreffe").Elements("documentParIdentifiantCommande"))
            {
                CommandeInfogreffe? commande = null;
                string? refus;
                try { using var lecteur = element.CreateReader(); commande = CommandeInfogreffe.Lire(lecteur); refus = Illisible(commande); }
                catch (InvalidOperationException e) { refus = e.InnerException?.Message ?? e.Message; }
                if (refus is not null)
                {
                    var reference = element.Element("identifiantCommande")?.Element("referenceCommande")?.Value.Trim() is { Length: > 0 } r ? r : "sans référence";
                    var id = await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, CodeEdi, greffe, "XML", Encoding.UTF8.GetBytes(element.ToString()), null, reference, maintenant, ct);
                    var texte = $"Commande {reference} illisible, mise de côté (flux {id.ToString(CultureInfo.InvariantCulture)}) : {refus}";
                    await FluxEntrants.ModifierFluxAsync(commune, tx, id, EtatsFluxEntrant.ErreurIntegration, null, texte, ct);
                    cotes.Add(texte);
                    continue;
                }
                foreach (var d in commande!.document!)
                {
                    await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, CodeEdi, greffe, "XML", commande.PourUn(d).Octets(), null,
                        commande.identifiantCommande!.referenceCommande + "/" + d, maintenant, ct);
                    flux++;
                }
            }
        await FluxEntrants.FinirFichierAsync(commune, tx, fichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, maintenant, null, null, ct);
        await tx.CommitAsync(ct);
        return new BilanFichierInfogreffe(nom, fichier, flux, cotes, false, erreur);
    }

    /// <summary>Ce qui manque a une commande pour etre servie ; null si elle se lit. Sans livraison, sans reference ou sans objet, RIG v2 plante a l'integration.</summary>
    private static string? Illisible(CommandeInfogreffe c)
    {
        if (string.IsNullOrWhiteSpace(c.identifiantCommande?.referenceCommande)) return "sa référence manque";
        if (c.identifiantCommande.dateHeureCommande == default) return "sa date manque";
        if (c.coordonneesLivraison is null) return "sa livraison manque";
        if (c.document is not { Length: > 0 }) return "aucun document commandé";
        foreach (var d in c.document)
        {
            if (string.IsNullOrWhiteSpace(d.identifiantDocument?.typeDeProduit)) return "le type de produit d'un document manque";
            if (d.identifiantDocument.Item is null && d.Famille is not (FamilleInfogreffe.NonGere or FamilleInfogreffe.Inconnu)) return $"l'objet du document {d.identifiantDocument.typeDeProduit} manque";
        }
        return null;
    }

    // ================================================================================================= 2. INTEGRER

    /// <summary>Le refus d'une commande : son flux passe en erreur, avec ce texte (SetErreurIntegration).</summary>
    internal sealed class CommandeRefusee(string message) : Exception(message);

    /// <summary>Ce qu'une commande est devenue : sa demande, et si elle attend l'agent (deposee), une image (null) ou rien (servie).</summary>
    private sealed record Issue(int IdDemande, string Numero, bool Deposee, bool DejaRecue = false);

    /// <summary>IntegrerRig(greffe) : chaque flux extrait du greffe devient sa demande, dans une transaction de la base du greffe par commande.</summary>
    public static async Task<BilanCommandesInfogreffe> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, ReglagesInfogreffe reglages,
                                                                     DistributeurNumeros numeros, Func<DateTime> horloge, CancellationToken ct)
    {
        var flux = await FluxEntrants.AIntegrerAsync(commune, CodeEdi, greffe, ct);
        if (flux.Count == 0) return new BilanCommandesInfogreffe(greffe, 0, 0, 0, 0, 0, []);
        var (deposees, servies, deja, attente, erreurs) = (0, 0, 0, 0, new List<string>());
        var agent = await AgentAsync(baseGreffe, ct);
        foreach (var f in flux)
        {
            ct.ThrowIfCancellationRequested();
            var le = horloge();
            CommandeInfogreffe commande;
            try { commande = CommandeInfogreffe.Lire(f.Flux ?? []); }
            catch (InvalidOperationException e) { await ErreurAsync(f, $"flux illisible : {e.InnerException?.Message ?? e.Message}", le); continue; }
            var document = commande.document![0];
            var siteLocal = await SiteLocalAsync(commune, f.Id, ct);
            Issue? issue = null;
            string? refus = null;
            await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
            {
                var geste = new GesteEnCours(baseGreffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), agent, le, numeros);
                try
                {
                    if (await DejaRecueAsync(commune, f, commande, ct) is { } premiere) issue = premiere;
                    else issue = await IntegrerAsync(geste, greffe, f, commande, document, siteLocal, ct);
                    await tx.CommitAsync(ct);
                }
                catch (Exception e) when (e is CommandeRefusee or SqlException or InvalidOperationException)
                {
                    if (tx.Connection is not null) await tx.RollbackAsync(CancellationToken.None);
                    (issue, refus) = (null, e.Message);
                }
            }
            if (refus is not null) { await ErreurAsync(f, refus, le); continue; }
            // L'image d'un acte manque : le flux reste « extrait », repris a chaque passage (TraiterCommande, EdiTraitementCommandeBilanActe.cs:30-46).
            if (issue is null) { attente++; continue; }
            if (issue is { Deposee: false, DejaRecue: false } && !siteLocal)
                await RepondreAsync(commune, reglages, greffe, f.Id, document.identifiantSuiviCommande ?? "", commande.identifiantCommande!.referenceCommande!, ReponseInfogreffe.Ok, null, le, ct);
            await FluxEntrants.FinirFluxAsync(commune, f.Id, EtatsFluxEntrant.Integre, issue.IdDemande,
                $"{commande.identifiantCommande!.referenceCommande}/{document} ({issue.Numero})", null, le, ct);
            if (issue.DejaRecue) deja++; else if (issue.Deposee) deposees++; else servies++;
        }
        return new BilanCommandesInfogreffe(greffe, flux.Count, deposees, servies, deja, attente, erreurs);

        async Task ErreurAsync(FluxEntrantAIntegrer f, string message, DateTime le)
        {
            erreurs.Add($"Commande {f.Reference} (flux {f.Id.ToString(CultureInfo.InvariantCulture)}) : {message}");
            await FluxEntrants.FinirFluxAsync(commune, f.Id, EtatsFluxEntrant.ErreurIntegration, null, f.Reference, message, le, ct);
        }
    }

    /// <summary>L'agent des demandes : « amiservice » du greffe (son operateur RIG v2 les signe), sinon son seul nom.</summary>
    private static async Task<Appelant> AgentAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) Id FROM soc.Compte WHERE CompteWindows = @c ORDER BY Id", baseGreffe);
        cmd.Parameters.AddWithValue("@c", AgentEdi);
        return new Appelant(await cmd.ExecuteScalarAsync(ct) is int id ? id : 0, AgentEdi, "RIG v3/" + AgentEdi, false, false, false);
    }

    private static async Task<bool> SiteLocalAsync(SqlConnection commune, int idFlux, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT CASE WHEN CHARINDEX(CONVERT(varbinary(100), @e), r.Contenu) > 0 THEN 1 ELSE 0 END
            FROM edi.FluxEntrant AS f JOIN edi.FichierEntrant AS r ON r.Id = f.IdFichier WHERE f.Id = @id
            """, commune);
        cmd.Parameters.Add(new SqlParameter("@e", SqlDbType.VarChar, 100) { Value = EmetteurSiteLocal });
        cmd.Parameters.AddWithValue("@id", idFlux);
        return await cmd.ExecuteScalarAsync(ct) is 1;
    }

    /// <summary>La meme ligne de commande (reference et numero de suivi), deja integree par un autre flux : sa demande est reprise, rien n'est recree.</summary>
    private static async Task<Issue?> DejaRecueAsync(SqlConnection commune, FluxEntrantAIntegrer f, CommandeInfogreffe commande, CancellationToken ct)
    {
        var (reference, suivi) = (commande.identifiantCommande!.referenceCommande!, commande.document![0].identifiantSuiviCommande ?? "");
        await using var cmd = new SqlCommand("""
            SELECT Flux, RigId, Reference FROM edi.FluxEntrant
            WHERE CodeEdi = @edi AND Etat = @integre AND CodeGreffe = @g AND Id <> @id AND RigId IS NOT NULL AND LEFT(Reference, LEN(@r) + 1) = @r + '/' ORDER BY Id
            """, commune);
        cmd.Parameters.AddWithValue("@edi", CodeEdi);
        cmd.Parameters.AddWithValue("@integre", EtatsFluxEntrant.Integre);
        cmd.Parameters.AddWithValue("@g", f.CodeGreffe);
        cmd.Parameters.AddWithValue("@id", f.Id);
        cmd.Parameters.AddWithValue("@r", reference);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var autre = CommandeInfogreffe.Lire((byte[])r[0]);
            if ((autre.document![0].identifiantSuiviCommande ?? "") != suivi) continue;
            var numero = Regex.Match(r.IsDBNull(2) ? "" : r.GetString(2), @"\(([^()]*)\)$").Groups[1].Value;
            return new Issue(r.GetInt32(1), numero, false, DejaRecue: true);
        }
        return null;
    }

    private static Task<Issue?> IntegrerAsync(GesteEnCours geste, string greffe, FluxEntrantAIntegrer f, CommandeInfogreffe c, DocumentInfogreffe d, bool siteLocal, CancellationToken ct)
        => d.Famille switch
        {
            FamilleInfogreffe.EtatEndetement or FamilleInfogreffe.Faillite or FamilleInfogreffe.EtatEndetementNI or FamilleInfogreffe.EtatEndetementRequisition
                or FamilleInfogreffe.NonOpposition => DeposerAsync(geste, greffe, f, c, d, siteLocal, ct),
            FamilleInfogreffe.Kbis => KbisAsync(geste, greffe, f, c, d, ct),
            FamilleInfogreffe.Acte => ActeAsync(geste, greffe, f, c, d, ct),
            FamilleInfogreffe.Bilan or FamilleInfogreffe.BilanSimplifie => BilanAsync(geste, greffe, f, c, d, ct),
            FamilleInfogreffe.Jugement or FamilleInfogreffe.Ordonnance => JudiciaireAsync(geste, f, c, d, ct),
            FamilleInfogreffe.NonGere => throw new CommandeRefusee($"On ne sait pas gérer ce type de document {d.identifiantDocument!.typeDeProduit}"),
            _ => throw new CommandeRefusee($"On ne connaît pas ce type de document {d.identifiantDocument!.typeDeProduit}"),
        };

    /// <summary>ExteliaTools.NumGestionFromInfogreffeToRig (:41-81) : « 02B1058 » devient « 2002B1058 » ; AC, M et P deviennent AC sur quatre chiffres.</summary>
    internal static string NumeroGestion(string? recu)
    {
        var m = Regex.Match(recu ?? "", "([0-9]+)([A-Z]+)([0-9]+)");
        if (!m.Success) return recu ?? "";
        var annee = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        if (annee < 100) annee += annee > 53 ? 1900 : 2000;
        var (lettre, taille) = m.Groups[2].Value is "AC" or "M" or "P" ? ("AC", 4) : (m.Groups[2].Value, m.Groups[3].Length);
        return annee.ToString(CultureInfo.InvariantCulture) + lettre + int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture).ToString("D" + taille.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------------------------------------ la demande, commune a tous les produits

    /// <summary>MetierRig.GetNomDestinataire : les lignes 1 a 3 de la livraison, chacune suivie d'un « | ».</summary>
    private static string NomDestinataire(LivraisonInfogreffe l)
        => string.Concat(new[] { l.adresseLigne1, l.adresseLigne2, l.adresseLigne3 }.Select(x => (x ?? "").Trim()).Where(x => x.Length > 0).Select(x => x + "|"));

    /// <summary>CreateDemandeEtCourrier : « Commande <titre> n° <reference> <destinataire> », avec son arrivee, close (V) ou ouverte (Q). Aucune affaire.</summary>
    private static async Task<(int Id, string Numero)> DemandeAsync(GesteEnCours geste, string titre, string? indicatif, int? dossier, CommandeInfogreffe c, bool close,
                                                                    CancellationToken ct, string complement = "")
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) throw new CommandeRefusee(refus!);
        var nom = $"Commande {titre} n° {c.identifiantCommande!.referenceCommande} {NomDestinataire(c.coordonneesLivraison!).Replace('|', ' ').Trim()}";
        var etat = close ? "V" : CreationV2.EtatQualifiee;
        var valeurs = new Dictionary<string, object?>
        {
            ["DMND_NUM_DEMANDE"] = numero, ["DMND_NOM"] = FluxEntrants.Couper(FluxEntrants.Couper(nom, 255) + complement, 255), ["DMND_NUM_INDICATIF"] = AdresseCommandeInfogreffe.Vide(FluxEntrants.Couper(indicatif, 14)),
            ["DMND_ETAT_DEMANDE"] = etat, ["DMND_EN_COURS"] = !close, ["DMND_CODE_PROSS"] = Processus, ["DMND_ID_DSRCS"] = dossier,
            ["DMND_NOM_UTILISATEUR"] = geste.Agent.NomAffiche, ["DMND_DATE_CREATION"] = geste.Maintenant, ["DMND_DATE_MODIFICATION"] = geste.Maintenant,
            ["DMND_DATE_VALIDATION"] = close ? geste.Maintenant : null, ["DMND_FOCUS"] = false, ["DMND_ARRIVEE_SAISIE"] = false, ["DMND_EDITION"] = false,
            ["DMND_INHIBEE"] = false, ["DMND_FACTURE"] = false,
        };
        var presentes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct);
        var (id, refusArrivee) = await CreationV2.InsererDemandeAvecArriveeAsync(geste, Processus, etat,
            valeurs.Where(v => presentes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        return id is { } cree ? (cree, numero) : throw new CommandeRefusee(refusArrivee!);
    }

    private static async Task<int?> DossierAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.Dossier WHERE Genre = 'Rcs' AND NumeroGestion = @n ORDER BY Id", ct, new SqlParameter("@n", numero));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    // ------------------------------------------------------------------------------------------------ COMMANDE_WEB : l'ecran et l'automate decident

    /// <summary>TraiterCommandeAuGreffe et _EnregistrerCommandeAuGreffe : la demande ouverte et sa ligne COMMANDE_WEB « A », avec le flux recu.</summary>
    private static async Task<Issue?> DeposerAsync(GesteEnCours geste, string greffe, FluxEntrantAIntegrer f, CommandeInfogreffe c, DocumentInfogreffe d, bool siteLocal, CancellationToken ct)
    {
        var (reference, suivi) = (FluxEntrants.Couper(c.identifiantCommande!.referenceCommande, 100)!, FluxEntrants.Couper(d.identifiantSuiviCommande ?? "", 100)!);
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) c.CMDWB_ID_DMND, d.DMND_NUM_DEMANDE FROM v2.COMMANDE_WEB AS c WITH (UPDLOCK, HOLDLOCK) LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = c.CMDWB_ID_DMND
            WHERE c.CMDWB_CODE_GREFFE = @g AND c.CMDWB_REFERENCE_COMMANDE = @r AND c.CMDWB_NUMERO_SUIVI = @s
            """, ct, new SqlParameter("@g", greffe), new SqlParameter("@r", reference), new SqlParameter("@s", suivi)))
            if (await r.ReadAsync(ct))
                return r.IsDBNull(1) ? throw new CommandeRefusee($"Commande déjà posée au greffe mais demande {r[0]} introuvable") : new Issue(r.GetInt32(0), r.GetString(1), true, DejaRecue: true);

        var objet = d.identifiantDocument!.Item!;
        var siren = objet switch { PrivilegeInfogreffe p => p.siren, ProduitSimpleInfogreffe p => p.siren, NonOppositionInfogreffe n => n.siren, _ => null };
        var (titre, indicatif, complement, dossier) = ("", (string?)null, "", (int?)null);
        if (objet is ProduitSimpleInfogreffe faillite)
        {
            // « F » : un numero de non-inscrit (NI) chez Infogreffe (EdiTraitementCommandeFaillite.cs:20-23).
            var gestion = (faillite.numeroGestion ?? "").ToUpperInvariant() is var n && n.Contains('F') ? n.Replace("F", "NI") : faillite.numeroGestion;
            (titre, indicatif) = ("Etat de faillite ou de non faillite", NumeroGestion(gestion));
            dossier = await DossierAsync(geste, gestion ?? "", ct);
        }
        else if (objet is NonOppositionInfogreffe) (titre, complement) = ("Certificat de non-opposition", " Siren : " + (siren ?? "").Trim());

        var (demande, numero) = await DemandeAsync(geste, titre, indicatif, dossier, c, close: false, ct, complement);
        var voies = await AdresseCommandeInfogreffe.TypesDeVoie.LireAsync(geste, ct);
        var adresse = await AdresseCommandeInfogreffe.DecouperAsync(geste, c.coordonneesLivraison, voies, ct);
        await geste.InsererAsync("v2.COMMANDE_WEB", "CMDWB_ID_CMDWB", new Dictionary<string, object?>
        {
            ["CMDWB_ID_DMND"] = demande, ["CMDWB_ID_FLUENT"] = f.Id, ["CMDWB_CODE_GREFFE"] = greffe, ["CMDWB_ORIGINE"] = siteLocal ? "SL" : "IG",
            ["CMDWB_REFERENCE_COMMANDE"] = reference, ["CMDWB_NUMERO_SUIVI"] = suivi, ["CMDWB_DATE_COMMANDE"] = c.identifiantCommande.dateHeureCommande,
            ["CMDWB_TYPE_MEDIA"] = Texte(c.identifiantCommande.typeMedia, 50), ["CMDWB_FAMILLE"] = (byte)d.Famille, ["CMDWB_TYPE_PRODUIT"] = Texte(d.identifiantDocument.typeDeProduit, 10),
            ["CMDWB_NB_EXEMPLAIRES"] = checked((short)Math.Max(1, d.Exemplaires)), ["CMDWB_COMMENTAIRE"] = Texte(d.commentaire, 500), ["CMDWB_SITE_LOCAL"] = siteLocal,
            ["CMDWB_SIREN"] = Texte(siren, 9), ["CMDWB_DENOMINATION"] = Texte((objet as PrivilegeInfogreffe)?.nomDenoRequisition, 255), ["CMDWB_FLUX"] = f.Flux,
            ["CMDWB_NOM_REQUERANT"] = Texte(AdresseCommandeInfogreffe.NomDuRequerant(c.coordonneesLivraison, voies), 255),
            ["CMDWB_ID_ADRBS"] = adresse is null ? null : await AdresseCommandeInfogreffe.ReprendreOuCreerAsync(geste, adresse, ct),
            ["CMDWB_ETAT"] = "A", ["CMDWB_DATE_CREATION"] = geste.Maintenant, ["CMDWB_DATE_MODIFICATION"] = geste.Maintenant,
        }, ct);
        return new Issue(demande, numero, true);

        static string? Texte(string? s, int n) => AdresseCommandeInfogreffe.Vide(FluxEntrants.Couper(s, n));
    }

    // ------------------------------------------------------------------------------------------------ Kbis, actes, bilans : servis sans agent

    private static async Task<Issue?> KbisAsync(GesteEnCours geste, string greffe, FluxEntrantAIntegrer f, CommandeInfogreffe c, DocumentInfogreffe d, CancellationToken ct)
    {
        var o = (ProduitSimpleInfogreffe)d.identifiantDocument!.Item!;
        o.numeroGestion = NumeroGestion(o.numeroGestion);
        var dossier = await DossierAsync(geste, o.numeroGestion, ct) ?? throw new CommandeRefusee($"le DossierRCS {o.numeroGestion}/{greffe} n'a pas été trouvé");
        return await ServirAsync(geste, f, c, d, "KBIS", o.numeroGestion, dossier, "KBISEDIT_1_PDF", "SECURISE", null, null, ct);
    }

    /// <summary>Un depot du dossier et une de ses pieces, comme la commande les designe.</summary>
    private sealed record Piece(int Id, int Depot, string NumeroDepot, DateTime Date, DateTime? Cloture, string Type, DateTime? DateActe, bool Image, long Rang);

    private static async Task<List<Piece>> PiecesAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        // Le « chrono » d'Infogreffe (ACTDP_NUM_INFOGREFFE, non repris au modele neuf) est le rang de la piece dans son depot : 666 sur 666 commandes d'acte de RIG_DEV depuis 2025.
        await using var r = await geste.LireAsync("""
            SELECT a.Id, d.Id, d.NumeroDepot, CAST(d.DateDepot AS datetime), CAST(e.DateCloture AS datetime), a.TypeActe, CAST(a.DateActe AS datetime),
                   CAST(CASE WHEN a.GuidDocument IS NULL THEN 0 ELSE 1 END AS bit), ROW_NUMBER() OVER (PARTITION BY d.Id ORDER BY a.Ordre, a.Id)
            FROM rcs.Depot AS d JOIN rcs.ActeDepose AS a ON a.IdDepot = d.Id LEFT JOIN rcs.Exercice AS e ON e.Id = d.IdExercice
            WHERE EXISTS (SELECT 1 FROM rcs.Action AS x WHERE x.IdDepot = d.Id AND x.IdDossier = @s) ORDER BY d.Id, a.Ordre, a.Id
            """, ct, new SqlParameter("@s", dossier));
        var pieces = new List<Piece>();
        while (await r.ReadAsync(ct))
            pieces.Add(new(r.GetInt32(0), r.GetInt32(1), r.GetString(2).Trim(), r.GetDateTime(3), r.IsDBNull(4) ? null : r.GetDateTime(4), r.GetString(5).Trim(),
                           r.IsDBNull(6) ? null : r.GetDateTime(6), r.GetBoolean(7), r.GetInt64(8)));
        return pieces;
    }

    /// <summary>EdiTraitementCommandeActe.InitDossierCommande : le depot par son numero et sa date (a defaut la date d'un de ses actes), l'acte par son chrono.</summary>
    private static async Task<Issue?> ActeAsync(GesteEnCours geste, string greffe, FluxEntrantAIntegrer f, CommandeInfogreffe c, DocumentInfogreffe d, CancellationToken ct)
    {
        var o = (ActeInfogreffe)d.identifiantDocument!.Item!;
        var acte = o.acteStandard ?? throw new CommandeRefusee("l'acte commandé n'est pas désigné");
        o.numeroGestion = NumeroGestion(o.numeroGestion);
        var dossier = await DossierAsync(geste, o.numeroGestion, ct) ?? throw new CommandeRefusee($"le DossierRCS {o.numeroGestion}/{greffe} n'a pas été trouvé");
        var pieces = await PiecesAsync(geste, dossier, ct);
        var duNumero = pieces.Where(p => p.NumeroDepot.EndsWith("/" + (acte.numeroDepot ?? "").PadLeft(6, '0'), StringComparison.Ordinal)).ToList();
        var depot = duNumero.FirstOrDefault(p => p.Date.Date == acte.dateDeDepot.Date) ?? duNumero.FirstOrDefault(p => p.DateActe?.Date == acte.dateDeDepot.Date);
        if (depot is null)
            throw new CommandeRefusee($"Le DepotRcs {acte.numeroDepot} du {MessagesInfogreffe.Jour(acte.dateDeDepot)} n'a pas été trouvé (dossier {o.numeroGestion})");
        acte.numeroDepotComplet = depot.Date.Date == acte.dateDeDepot.Date ? depot.NumeroDepot : acte.numeroDepot + " du " + MessagesInfogreffe.Jour(acte.dateDeDepot);
        var piece = pieces.FirstOrDefault(p => p.Depot == depot.Depot && p.Rang.ToString(CultureInfo.InvariantCulture) == acte.chronoActe)
            ?? throw new CommandeRefusee($"L'ActeDepose numero {acte.chronoActe} n'a pas été trouvé pour le DepotRcs {acte.numeroDepotComplet} (dossier {o.numeroGestion})");
        return await PieceAsync(geste, greffe, f, c, d, piece, dossier, o.numeroGestion, $"Acte ({depot.NumeroDepot}/{piece.Type})", "CMDACTE_1_PDF", o.codeGreffe, ct);
    }

    /// <summary>EdiTraitementCommandeBilan.InitDossierCommande : le depot par son numero complet, sinon par son numero et la cloture ; la piece BILA, ou BILAS simplifiee.</summary>
    private static async Task<Issue?> BilanAsync(GesteEnCours geste, string greffe, FluxEntrantAIntegrer f, CommandeInfogreffe c, DocumentInfogreffe d, CancellationToken ct)
    {
        var o = (BilanInfogreffe)d.identifiantDocument!.Item!;
        o.numeroGestion = NumeroGestion(o.numeroGestion);
        var dossier = await DossierAsync(geste, o.numeroGestion, ct) ?? throw new CommandeRefusee($"le DossierRCS {o.numeroGestion}/{greffe} n'a pas été trouvé");
        var pieces = await PiecesAsync(geste, dossier, ct);
        var depot = string.IsNullOrEmpty(o.numeroDepotComplet)
            ? pieces.FirstOrDefault(p => p.NumeroDepot.EndsWith("/" + (o.numeroDepot ?? "").PadLeft(6, '0'), StringComparison.Ordinal) && p.Cloture?.Date == o.dateDeCloture.Date)
            : pieces.FirstOrDefault(p => p.NumeroDepot == o.numeroDepotComplet);
        if (string.IsNullOrEmpty(o.numeroDepotComplet)) o.numeroDepotComplet = depot?.NumeroDepot ?? o.numeroDepot + " du " + MessagesInfogreffe.Jour(o.dateDeCloture);
        if (depot is null) throw new CommandeRefusee($"Le DepotRcs {o.numeroDepotComplet} n'a pas été trouvé (dossier {o.numeroGestion})");
        var simplifie = d.Famille == FamilleInfogreffe.BilanSimplifie;
        var type = simplifie && !o.utilisateurHabiliteBilanConfidentiel ? "BILAS" : "BILA";
        var piece = pieces.FirstOrDefault(p => p.Depot == depot.Depot && p.Type == type)
            ?? throw new CommandeRefusee($"L'ActeDepose n'a pas été trouvé pour le DepotRcs {o.numeroDepotComplet} (dossier {o.numeroGestion})");
        return await PieceAsync(geste, greffe, f, c, d, piece, dossier, o.numeroGestion, $"{(simplifie ? "Bilan Simplifie" : "Bilan")} ({depot.NumeroDepot})", "CMDBILAN_1_PDF", o.codeGreffe, ct);
    }

    /// <summary>Une piece qui a son image est servie, et l'attente notee dessus effacee ; sans image, l'attente est notee et rien n'est cree (null).</summary>
    private static async Task<Issue?> PieceAsync(GesteEnCours geste, string greffe, FluxEntrantAIntegrer f, CommandeInfogreffe c, DocumentInfogreffe d, Piece piece,
                                                 int dossier, string gestion, string titre, string modele, string? greffeDocument, CancellationToken ct)
    {
        if (!piece.Image)
        {
            await geste.EcrireAsync("UPDATE rcs.ActeDepose SET IdFluxCommandeWeb = @f, CommandeWebLe = @le WHERE Id = @id AND IdFluxCommandeWeb IS NULL", ct,
                new SqlParameter("@f", f.Id), new SqlParameter("@le", c.identifiantCommande!.dateHeureCommande), new SqlParameter("@id", piece.Id));
            return null;
        }
        await geste.EcrireAsync("UPDATE rcs.ActeDepose SET IdFluxCommandeWeb = NULL, CommandeWebLe = NULL WHERE Id = @id AND IdFluxCommandeWeb IS NOT NULL", ct, new SqlParameter("@id", piece.Id));
        return await ServirAsync(geste, f, c, d, titre, gestion, dossier, modele, "NORMAL", piece.Id, greffeDocument == greffe ? null : greffeDocument, ct);
    }

    /// <summary>CreationDemandePourPlieuse : la demande close, son destinataire dans la file des commandes, le recapitulatif CMDWEB_1_IMP et le document.</summary>
    private static async Task<Issue?> ServirAsync(GesteEnCours geste, FluxEntrantAIntegrer f, CommandeInfogreffe c, DocumentInfogreffe d, string titre, string gestion, int dossier,
                                                  string modele, string bac, int? piece, string? greffeDocument, CancellationToken ct)
    {
        // Une panne entre les deux bases laisse la demande ecrite et le flux « extrait » : la demande de CE flux est reprise, pas refaite.
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d JOIN v2.LIGNE_EDITION AS l ON l.LGEDT_ID_DMND = d.DMND_ID_DMND
            WHERE d.DMND_CODE_PROSS = @p AND d.DMND_ID_DSRCS = @s AND l.LGEDT_CODE_MODELE_DOC = 'CMDWEB_1_IMP' AND l.LGEDT_TEXTE_PARAMETRE LIKE @f
            """, ct, new SqlParameter("@p", Processus), new SqlParameter("@s", dossier), new SqlParameter("@f", $"FLUX[_]ID={f.Id.ToString(CultureInfo.InvariantCulture)};FLUX[_]CODEGREFFE={BaseDesFlux};%")))
            if (await r.ReadAsync(ct)) return new Issue(r.GetInt32(0), r.GetString(1), false);

        var (demande, numero) = await DemandeAsync(geste, titre, gestion, dossier, c, close: true, ct);
        var destinataire = await DestinataireAsync(geste, c.coordonneesLivraison!, ct);
        var sceau = await SceauAsync(geste, ct);
        var utilisateur = await UtilisateurAsync(geste, demande, ct);
        ParametresV2 Flux() => new ParametresV2().Fixer("FLUX_ID", f.Id.ToString(CultureInfo.InvariantCulture)).Fixer("FLUX_CODEGREFFE", BaseDesFlux);
        await LigneAsync("CMDWEB_1_IMP", 1, 1, "NORMAL", false, Flux().Fixer("REFERENCE", c.identifiantCommande!.referenceCommande).Fixer("IDENT_CLIENT", c.identificationClient ?? "")
            .Fixer("DATE_CMD", c.identifiantCommande.dateHeureCommande.ToString(@"dd\/MM\/yyyy à HH\hmm", CultureInfo.InvariantCulture)));
        var parametres = Flux().Fixer("Type", NomFamille(d.Famille)).Fixer("numGestion", gestion);
        if (piece is { } p) parametres.Fixer("idActeDepose", p.ToString(CultureInfo.InvariantCulture));
        if (greffeDocument is not null) parametres.Fixer("codeGreffeVidiged", greffeDocument);
        await LigneAsync(modele, 2, d.Exemplaires, bac, true, parametres);
        return new Issue(demande, numero, false);

        async Task LigneAsync(string code, short rang, int nombre, string bacLigne, bool rectoVerso, ParametresV2 texte)
        {
            var ligne = await LignesEditionV2.AjouterAsync(geste, demande, code, rang, Imprimante, sceau, ct, checked((short)nombre), bacLigne, rectoVerso, destinataire, utilisateur, differe: true);
            await geste.EcrireAsync("UPDATE v2.LIGNE_EDITION SET LGEDT_TEXTE_PARAMETRE = @t WHERE LGEDT_ID_LGEDT = @l", ct, new SqlParameter("@t", texte.ToString()), new SqlParameter("@l", ligne));
        }
    }

    /// <summary>L'imprimante des editions de l'EDI (AddLigneEdition(..., « Production », ...)).</summary>
    private const string Imprimante = "Production";

    /// <summary>FLUX_CODEGREFFE : la base ou vit le flux (chez RIG v2 le « greffe » EDI ; ici edi.FluxEntrant de la base commune).</summary>
    internal const string BaseDesFlux = "RIGV3";

    /// <summary>Le nom du type, relu par le recapitulatif (MetierRig.GetTypeProduitByName).</summary>
    private static string NomFamille(FamilleInfogreffe f) => f.ToString();

    private static async Task<int?> UtilisateurAsync(GesteEnCours geste, int demande, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT DMND_ID_UTLST FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@d", demande));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
    }

    /// <summary>Categorie.GetSceauParDefaut (Categorie.cs:204-226) : le sceau de la famille du type de demande, sinon de son domaine.</summary>
    private static async Task<string> SceauAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) COALESCE(NULLIF(f.FamilleDossier, ''), d.FamilleDossier, '') FROM rec.TypeDemande AS t
            JOIN rec.TypeDemande AS f ON f.Id = t.IdFamille JOIN rec.TypeDemande AS d ON d.Id = f.IdDomaine WHERE t.Reference = @p ORDER BY t.Id
            """, ct, new SqlParameter("@p", Processus));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : "";
    }

    /// <summary>MetierRig.CreateInfoDestinataire et InfoDestinataire.MAJBlocAdresse, dans le lot ouvert de la file DIFFERE_PROCESSUS_CMD_WEB (« AMITEL »).</summary>
    private static async Task<int> DestinataireAsync(GesteEnCours geste, LivraisonInfogreffe l, CancellationToken ct)
    {
        var (nom, codePostal, ville, voie) = (NomDestinataire(l), (l.codePostal ?? "").Trim(), (l.bureauDistributeur ?? "").Trim(), (l.adresseLigne4 ?? "").Replace("\n", "|").Replace("\r", ""));
        var recu = (l.codePays ?? "").Trim();
        if (await FauxEtrangerAsync(geste, codePostal, ville, ct)) recu = "FR";
        var (pays, libelle) = ("", "");
        if (recu.Length > 0)
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) Code, ISNULL(MajusculeSansAccent, ''), ISNULL(Libelle, '') FROM ref.Pays WHERE CodeInfogreffe = @c ORDER BY Code", ct, new SqlParameter("@c", recu));
            if (await r.ReadAsync(ct))
            {
                (pays, libelle) = (r.GetString(0).Trim(), r.GetString(2).Trim());
                if (!string.Equals(recu, "FR", StringComparison.OrdinalIgnoreCase)) ville += (ville.Length > 0 ? "  (" : "") + r.GetString(1).Trim() + ")";
            }
        }
        if (codePostal.Length + ville.Length + nom.Length == 0) throw new CommandeRefusee("L'adresse de la commande KBIS est incorrecte. ");
        var bloc = nom + "|" + voie.Trim() + "|" + (codePostal.Length > 0 ? codePostal + " " : "") + ville
                   + (pays is not ("" or "FRA") ? "|" + libelle.ToUpper(CultureInfo.GetCultureInfo("fr-FR")) : "");
        return await geste.InsererAsync("v2.INFO_DESTINATAIRE", "INFDS_ID_INFDS", new Dictionary<string, object?>
        {
            ["INFDS_ID_TRTED"] = await LotOuvertAsync(geste, await EcritureCommandesWeb.ReglageAsync(geste, "DIFFERE_PROCESSUS_CMD_WEB", ct), ct), ["INFDS_TRANSMISSION"] = "IMP", ["INFDS_NOM_DESTINATAIRE"] = AdresseCommandeInfogreffe.Vide(FluxEntrants.Couper(nom, 255)),
            ["INFDS_FORMAT_NON_STRUCTURE"] = false, ["INFDS_BLOC_ADRESSE"] = FluxEntrants.Couper(bloc.Replace("||", "|"), 800), ["INFDS_NOM_VOIE"] = AdresseCommandeInfogreffe.Vide(FluxEntrants.Couper(voie, 35)),
            ["INFDS_CODE_POSTAL"] = AdresseCommandeInfogreffe.Vide(FluxEntrants.Couper(codePostal, 9)), ["INFDS_LOCALITE_POSTALE"] = AdresseCommandeInfogreffe.Vide(FluxEntrants.Couper(ville, 35)),
            ["INFDS_PAYS"] = AdresseCommandeInfogreffe.Vide(pays), ["INFDS_CLIENT"] = false, ["INFDS_LOT_PRET"] = false, ["INFDS_LOT_TRANSMIS"] = false, ["INFDS_TYPE_ADRESSE"] = "P",
        }, ct);
    }

    /// <summary>DetectionFauxEtrangers : un code postal et une ville de France, sous un autre pays, sont en France.</summary>
    private static async Task<bool> FauxEtrangerAsync(GesteEnCours geste, string codePostal, string ville, CancellationToken ct)
    {
        var i = ville.IndexOf("CEDEX", StringComparison.Ordinal);
        var v = (i > 0 ? ville[..i].Trim() : ville).Replace(' ', '-');
        await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM ref.Commune WHERE CodePostal = @cp AND (NomMajuscule = @v OR LocalitePostale = @v)", ct,
            new SqlParameter("@cp", codePostal), new SqlParameter("@v", v));
        return await r.ReadAsync(ct);
    }

    /// <summary>FileEdition.GetFileEdition(nom) puis GetTraitementEditionOuverte : le lot ouvert de la file, cree s'il n'y en a pas.</summary>
    internal static async Task<int> LotOuvertAsync(GesteEnCours geste, string? nom, CancellationToken ct)
    {
        int file;
        object? auto, imprimante;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) f.FLEDT_ID_FLEDT, f.FLEDT_IMPRESSION_AUTO, f.FLEDT_IMPRIMANTE1,
                   (SELECT TOP (1) t.TRTED_ID_TRTED FROM v2.TRAITEMENT_EDITION AS t WITH (UPDLOCK, HOLDLOCK) WHERE t.TRTED_ID_FLEDT = f.FLEDT_ID_FLEDT AND t.TRTED_CLOTURE = 0 ORDER BY t.TRTED_ID_TRTED)
            FROM v2.FILE_EDITION AS f WHERE f.FLEDT_NOM_RIG = @n ORDER BY f.FLEDT_ID_FLEDT
            """, ct, new SqlParameter("@n", (object?)nom ?? DBNull.Value)))
        {
            if (!await r.ReadAsync(ct)) throw new CommandeRefusee($"la file d'édition « {nom} » n'existe pas dans ce greffe (pour les commandes : réglage DIFFERE_PROCESSUS_CMD_WEB)");
            if (!r.IsDBNull(3)) return r.GetInt32(3);
            (file, auto, imprimante) = (r.GetInt32(0), r[1], r[2]);
        }
        var lot = await geste.InsererAsync("v2.TRAITEMENT_EDITION", "TRTED_ID_TRTED", new Dictionary<string, object?>
        {
            ["TRTED_ID_FLEDT"] = file, ["TRTED_DATE_OUVERTURE"] = geste.Maintenant, ["TRTED_CLOTURE"] = false, ["TRTED_EN_COURS"] = false, ["TRTED_FIN_TRANSMISSION"] = false,
            ["TRTED_IMPRESSION"] = false, ["TRTED_IMPRESSION_AUTO"] = auto is true, ["TRTED_IMPRIMANTE1"] = imprimante is DBNull ? null : imprimante, ["TRTED_REPARTIR"] = false,
        }, ct);
        await geste.EcrireAsync("UPDATE v2.FILE_EDITION SET FLEDT_ID_TRTED = @t WHERE FLEDT_ID_FLEDT = @f", ct, new SqlParameter("@t", lot), new SqlParameter("@f", file));
        return lot;
    }

    // ------------------------------------------------------------------------------------------------ jugements et ordonnances

    /// <summary>La requete du bordereau (REQUETE_SQL de BORDEREAU_RIG) : les documents du meme groupe d'impression et de la meme commande.</summary>
    private static string RequeteBordereau(string suivi, bool ordonnance)
        => "select  dmned_libelle_document as 'TYPE',dmned_nombre_exemplaire as 'NB_EXEMPLAIRE',Case dmned_libelle_document  when 'Jugement' then ' numéro ' + dbo.GetParametreEdition (dmned_parametre_generation, 'num_role')   + ' en date du '   + dbo.GetParametreEdition (dmned_parametre_generation, 'date_jugement')"
           + "  when 'Extrait KBIS' then   'de la société '   + dbo.GetParametreEdition (dmned_parametre_generation, 'denomination_sociale')   + ' - ('   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_gestion')   + ')'"
           + "  when 'Bilan' then   'de la société '   + dbo.GetParametreEdition (dmned_parametre_generation, 'denomination_sociale')   + ' - ('   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_gestion')   + ') pour l''année'   + dbo.GetParametreEdition (dmned_parametre_generation, 'annee')"
           + "  when 'Etat de faillite ou de non faillite' then   'de la société '   + dbo.GetParametreEdition (dmned_parametre_generation, 'requis')   + ' - (RCS : '   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_siren')   + ' : '   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_gestion')   + ')'"
           + "  when 'Etat d''inscription' then   '- (RCS : '   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_siren')   + ')'"
           + (ordonnance ? " when 'Commande ordonnance JC ou PDT en matière de procédure collective' then   '- (Affaire : '   + dbo.GetParametreEdition (dmned_parametre_generation, 'NUMERO_AFFAIRE')   + ' décision du : ' + dbo.GetParametreEdition (dmned_parametre_generation, 'DATE_DECISION')   + ')'" : "")
           + "  else null end As PARAM from demande_edition where dmned_num_groupe = #NUMERO_GROUPE# and dbo.getparametreedition (dmned_parametre_generation, 'NUMERO_COMMANDE')='" + suivi.Replace("'", "''") + "'";

    /// <summary>EdiTraitementCommandeJugement et EdiTraitementCommandeOrdonnances : la demande close, le bordereau puis le rapport. Les parametres sont ceux
    /// que RIG v2 garde (CorrigeParametre retire ceux qui ont leur colonne), dans son ordre alphabetique.</summary>
    private static async Task<Issue?> JudiciaireAsync(GesteEnCours geste, FluxEntrantAIntegrer f, CommandeInfogreffe c, DocumentInfogreffe d, CancellationToken ct)
    {
        var o = (JudiciaireInfogreffe)d.identifiantDocument!.Item!;
        var ordonnance = d.Famille == FamilleInfogreffe.Ordonnance;
        var (suivi, l) = (d.identifiantSuiviCommande ?? "", c.coordonneesLivraison!);
        // Meme reprise que ServirAsync : ces editions portent le numero de suivi de la commande.
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = d.DMND_ID_DMND
            WHERE d.DMND_CODE_PROSS = @p AND d.DMND_DATE_CREATION >= (SELECT DATEADD(day, -31, @le)) AND e.DMNED_PARAMETRE_GENERATION LIKE @s
            """, ct, new SqlParameter("@p", Processus), new SqlParameter("@le", geste.Maintenant), new SqlParameter("@s", $"%NUMERO[_]COMMANDE=\"{suivi}\"%REFERENCE[_]COMMANDE=\"{c.identifiantCommande!.referenceCommande}\"%")))
            if (await r.ReadAsync(ct)) return new Issue(r.GetInt32(0), r.GetString(1), false);

        var (demande, numero) = await DemandeAsync(geste, ordonnance ? "Ordonnance du juge commissaire ou du président en matière de procédure collective" : "Jugement",
                                                   NumeroGestion(o.numeroAffaire), null, c, close: true, ct);
        // GetAdresse(info) : la ligne 4 (la voie du destinataire), le code postal, la ville ; les lignes 1 a 3 sont le nom.
        var nom = NomDestinataire(l).Replace("|", " ");
        var (codePostal, ville) = ((l.codePostal ?? "").Trim(), (l.bureauDistributeur ?? "").Trim());
        var adresse = (" " + FluxEntrants.Couper((l.adresseLigne4 ?? "").Replace("\n", "|").Replace("\r", ""), 35) + " " + codePostal + " " + ville + " ").Replace("  ", " ").Trim();
        var jour = MessagesInfogreffe.Jour(c.identifiantCommande.dateHeureCommande);
        var (type, court) = ordonnance ? ("ReportOrdonnance", "Ordonnance") : ("ReportJugement", "Jugement");
        await EditionAsync(1, "BORDEREAU_RIG", ordonnance ? "Bordereau d'ordonnance" : "Bordereau de jugement", false, nom + " ", adresse.Replace("|", "\r\n"),
            ("Adresse", adresse.Split('|')[0]), ("ADRESSE_POSTALE_DESTINATAIRE", adresse.Split('|')[0]), ("CODE_POSTAL_DESTINATAIRE", codePostal), ("DATE_COMMANDE", jour),
            ("LIBELLE_DOCUMENT_COMMANDE", court), ("NOMBRE_LIGNE_SQL", "2"), ("NUMERO_COMMANDE", suivi), ("ORIGINE", "2"), ("REFERENCE_COMMANDE", c.identifiantCommande.referenceCommande!),
            ("REQUETE_SQL", RequeteBordereau(suivi, ordonnance)), ("TYPE_DE_DOCUMENT", type), ("VILLE_DESTINATAIRE", ville));
        if (ordonnance)
            await EditionAsync(2, "RPT_ORDONNANCE", "Commande ordonnance JC ou PDT en matière de procédure collective", true, nom, adresse,
                ("Adresse", adresse), ("DATE_COMMANDE", jour), ("DATE_DECISION", MessagesInfogreffe.Jour(o.dateJugement)), ("LIBELLE_DOCUMENT_COMMANDE", court), ("NOM_AFFAIRE", await AffaireAsync(geste, o.numeroAffaire, ct)),
                ("NOMBRE_EXEMPLAIRE_COMMANDES", d.Exemplaires.ToString(CultureInfo.InvariantCulture)), ("NUMERO_AFFAIRE", o.numeroAffaire ?? ""), ("NUMERO_COMMANDE", suivi), ("ORIGINE", "2"),
                ("REFERENCE_COMMANDE", c.identifiantCommande.referenceCommande!), ("TYPE_DE_DOCUMENT", type));
        else
            await EditionAsync(2, "RPT_JUGEMENT", "Jugement", true, nom, adresse,
                ("Adresse", adresse), ("DATE_COMMANDE", jour), ("DATE_JUGEMENT", MessagesInfogreffe.Jour(o.dateJugement)), ("LIBELLE_DOCUMENT_COMMANDE", court),
                ("NOMBRE_EXEMPLAIRE_COMMANDES", d.Exemplaires.ToString(CultureInfo.InvariantCulture)), ("NUM_ROLE", o.numeroAffaire ?? ""), ("NUMERO_COMMANDE", suivi), ("ORIGINE", "2"),
                ("REFERENCE_COMMANDE", c.identifiantCommande.referenceCommande!), ("TYPE_DE_DOCUMENT", type));
        return new Issue(demande, numero, false);

        async Task EditionAsync(int rang, string maquette, string libelle, bool rectoVerso, string designation, string bloc, params (string Cle, string? Valeur)[] parametres)
            => await EditionsV2.DemandeEditionAsync(geste, demande, EditionsV2.SansParametre(libelle, "REPORT_SQL"), libelle, null, null, "CommandeJudiciaire", Imprimante, ct, new Dictionary<string, object?>
            {
                ["DMNED_CODE_MAQUETTE"] = maquette, ["DMNED_NOMBRE_EXEMPLAIRE"] = checked((short)d.Exemplaires), ["DMNED_RECTO_VERSO"] = rectoVerso, ["DMNED_NB_TENTATIVES"] = 0, ["DMNED_MODE_ENVOI"] = 8,
                ["DMNED_DESIGNATION_DESTINATAIRE"] = FluxEntrants.Couper(designation, 255), ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = FluxEntrants.Couper(bloc, 800),
                ["DMNED_PARAMETRE_GENERATION"] = new XElement("PARAMETRES", parametres.Where(p => p.Valeur is not null).Select(p => new XAttribute(p.Cle, p.Valeur!))).ToString(SaveOptions.DisableFormatting),
            });
    }

    /// <summary>NOM_AFFAIRE : le nom courant de l'affaire de ce numero de role ; null (absent) si elle n'est pas au greffe.</summary>
    private static async Task<string?> AffaireAsync(GesteEnCours geste, string? role, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) INSTN_NOM_COURANT FROM v2.INSTANCE WHERE INSTN_NUM_ROLE = @n ORDER BY INSTN_ID_INSTN", ct, new SqlParameter("@n", role ?? ""));
        return await r.ReadAsync(ct) ? (r[0] as string ?? "").Replace("|", " ") : null;
    }

    // ================================================================================================= 3. REPONDRE, JUSQU'A LA PORTE D'ENVOI

    private static async Task RepondreAsync(SqlConnection commune, ReglagesInfogreffe reglages, string greffe, int idFlux, string suivi, string reference, string verdict, string? motif,
                                            DateTime le, CancellationToken ct)
    {
        var xml = ReponseInfogreffe.Composer(reglages, Codes(reglages, greffe), le, [(suivi, reference, verdict, motif)]).Octets();
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await FluxSortants.EcrireAsync(commune, tx, CodeEdi, greffe, idFlux, EtatsFluxSortant.Extrait, xml, "XML", $"{reference} ({suivi})", null, le, ct);
        await tx.CommitAsync(ct);
    }

    private static GreffeInfogreffe Codes(ReglagesInfogreffe reglages, string greffe)
        => reglages.Greffes.TryGetValue(greffe, out var g) ? g : throw new InvalidOperationException($"Le greffe {greffe} n'a pas ses codes Extelia (section Echanges:Infogreffe:{greffe}).");

    private const string ARepondre = """
        FROM v2.COMMANDE_WEB WHERE CMDWB_CODE_GREFFE = @g AND CMDWB_ORIGINE = 'IG' AND CMDWB_DATE_REPONSE_EDI IS NULL
          AND (CMDWB_ETAT = 'V' OR (CMDWB_ETAT = 'R' AND ISNULL(CMDWB_DATE_TRAITEMENT, CMDWB_DATE_MODIFICATION) <= @limite))
        """;

    private static SqlCommand Commande(string sql, SqlConnection cn, string greffe, DateTime maintenant)
    {
        var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.Add(new SqlParameter("@limite", SqlDbType.DateTime) { Value = maintenant.AddDays(-JoursAvantRejet) });
        return cmd;
    }

    public static async Task<bool> ReponsesDuesAsync(SqlConnection baseGreffe, string greffe, DateTime maintenant, CancellationToken ct)
    {
        await using var cmd = Commande($"SELECT CASE WHEN EXISTS (SELECT 1 {ARepondre}) THEN 1 ELSE 0 END", baseGreffe, greffe, maintenant);
        return await cmd.ExecuteScalarAsync(ct) is 1;
    }

    /// <summary>ExtraireRig (CmdWebReponseEdiSortant.cs) : le verdict du greffe sur chaque commande de COMMANDE_WEB decidee, une seule fois (CMDWB_DATE_REPONSE_EDI).
    /// Une commande jamais traitee n'est pas refusee d'office : l'abandon est desactive chez RIG v2 (NbJoursAvantAbandon = -1).</summary>
    public static async Task<int> RepondreDecideesAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, ReglagesInfogreffe reglages, DateTime maintenant, CancellationToken ct)
    {
        var dues = new List<(int Id, int? Flux, string Reference, string Suivi, string Etat, string? Motif)>();
        await using (var cmd = Commande($"SELECT CMDWB_ID_CMDWB, CMDWB_ID_FLUENT, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_ETAT, CMDWB_MOTIF {ARepondre} ORDER BY CMDWB_ID_CMDWB", baseGreffe, greffe, maintenant))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                dues.Add((r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.GetString(2), r.GetString(3), r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5)));
        var repondues = 0;
        foreach (var c in dues)
        {
            await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
            await using var marque = new SqlCommand("UPDATE v2.COMMANDE_WEB SET CMDWB_DATE_REPONSE_EDI = @le WHERE CMDWB_ID_CMDWB = @id AND CMDWB_ETAT = @e AND CMDWB_DATE_REPONSE_EDI IS NULL", baseGreffe, tx);
            marque.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = maintenant });
            marque.Parameters.AddWithValue("@id", c.Id);
            marque.Parameters.AddWithValue("@e", c.Etat);
            if (await marque.ExecuteNonQueryAsync(ct) != 1) continue;
            // Sans flux (reprise d'une base RIG v2), le numero de la commande en negatif, comme _CreateFluxReponse.
            await RepondreAsync(commune, reglages, greffe, c.Flux ?? -c.Id, c.Suivi, c.Reference, c.Etat == "V" ? ReponseInfogreffe.Ok : ReponseInfogreffe.Ko,
                c.Etat == "V" ? "" : c.Motif ?? "Commande rejetée par le greffe.", maintenant, ct);
            await tx.CommitAsync(ct);
            repondues++;
        }
        return repondues;
    }

    /// <summary>ConstruireFichier (CmdWebReponseEdiSortant.cs) : les reponses en attente du greffe, par paquets, dans un fichier COWE_REPONSE_COMMANDE au nom
    /// Extelia, depose dans <paramref name="dossierSortie"/>. RIEN N'EST ENVOYE : le transport n'est pas branche.</summary>
    public static async Task<IReadOnlyList<FichierReponseInfogreffe>> ConstruireAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe,
                                                                                      ReglagesInfogreffe reglages, string dossierSortie, DateTime maintenant, CancellationToken ct)
    {
        var (fichiers, codes) = (new List<FichierReponseInfogreffe>(), Codes(reglages, greffe));
        while (true)
        {
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var flux = (await FluxSortants.AReunirAsync(commune, tx, CodeEdi, [greffe], ct)).Take(Paquet).ToList();
            if (flux.Count == 0) return fichiers;
            var reponses = flux.SelectMany(f => ReponseInfogreffe.Lire(f.Flux).document ?? [])
                .Select(d => (d.identifiantSuiviCommande ?? "", d.referenceCommande ?? "", d.etatCommande?.codeEtatTraitement ?? ReponseInfogreffe.Ok, d.etatCommande?.libelleComplementaireEtatTraitement));
            var numero = await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, reglages.CodeNumTransmission, greffe, ct);
            var nom = DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, maintenant, reglages.TypeFichier, -1, reglages.Plateforme, "xml");
            var octets = ReponseInfogreffe.Composer(reglages, codes, maintenant, reponses).Octets();
            var id = await FluxSortants.InscrireFichierAsync(commune, tx, CodeEdi, "XML", reglages.IdfCft, maintenant, ct);
            Directory.CreateDirectory(dossierSortie);
            var chemin = Path.Combine(dossierSortie, nom);
            await FluxSortants.FinirFichierAsync(commune, tx, id, nom, octets, chemin, [.. flux.Select(f => f.Id)], maintenant, ct);
            await File.WriteAllBytesAsync(chemin, octets, ct);
            await tx.CommitAsync(ct);
            fichiers.Add(new FichierReponseInfogreffe(id, nom, flux.Count, chemin));
        }
    }
}

/// <summary>
/// LES COMMANDES D'INFOGREFFE AU FIL DE LA JOURNEE, planifiees comme les depots dematerialises (DematReception.cs). A chaque passage, pour un
/// greffe ACTIF : « recevoir » les fichiers de son dossier de reception (ranges dans « Traités » ou « Rejetés »), « integrer » les flux recus puis
/// lancer l'automate des commandes web sur celles qu'il peut decider, « preparer » les plis des commandes servies (InfogreffePlis.cs), « repondre » (deposer les verdicts dans le dossier de sortie, sans envoi).
/// ETEINT PAR DEFAUT : <see cref="CleGreffes"/> vide, rien n'est lu ni ecrit. Tant que RIG v2 d'un greffe recoit encore ses commandes, la V3 ne doit
/// pas les prendre aussi : on active un greffe le jour ou sa base RIG v2 est coupee. L'automate garde son propre interrupteur (reglage du greffe).
/// </summary>
public sealed class ReceptionCommandesInfogreffe(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, AutomateCommandesWeb automate, JournalErreurs journal,
                                                 ReglagesSupervision supervision, IConfiguration configuration, ILogger<ReceptionCommandesInfogreffe> log) : ITraitementDeFond, ITachePlanifiee
{
    public const string NomTraitement = "echanges-infogreffe-commandes";

    public const string ChargeRecevoir = "recevoir", ChargeIntegrer = "integrer", ChargePreparer = "preparer", ChargeRepondre = "repondre";

    /// <summary>Les greffes dont la V3 recoit les commandes : codes separes par des virgules, ou « * ». Vide : aucun.</summary>
    public const string CleGreffes = "Echanges:Infogreffe:CommandesGreffes";

    /// <summary>Le dossier ou les fichiers recus sont deposes. Obligatoire des qu'un greffe est actif, comme le dossier de sortie commun aux echanges.</summary>
    public const string CleDossierReception = "Echanges:Infogreffe:DossierReception";

    public const string DossierTraites = DematControlePieces.DossierTraites, DossierRejetes = DematControlePieces.DossierRejetes;

    public string Nom => NomTraitement;

    string ITachePlanifiee.Traitement => NomTraitement;

    private readonly string[] greffes = [.. (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    public bool EstActif(string code) => greffes.Contains("*") || greffes.Contains(code, StringComparer.OrdinalIgnoreCase);

    private string Exige(string cle) => configuration[cle] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim()
        : throw new InvalidOperationException($"{cle} est vide alors que {CleGreffes} = « {configuration[CleGreffes]} » : il vient de la base EDI de RIG v2 (traitements.md, ligne EdiCmdWeb).");

    /// <summary>Les reglages, sans defaut pour un code Extelia : il vient de la base EDI de RIG v2.</summary>
    public ReglagesInfogreffe Reglages()
    {
        var codes = configuration.GetSection("Echanges:Infogreffe").GetChildren().Where(s => s.Key.All(char.IsDigit))
            .ToDictionary(s => s.Key, s => new GreffeInfogreffe(s["CodeClient"] ?? "", s["CodeAbonne"] ?? "", s["CodeGreffeExtelia"] ?? ""), StringComparer.OrdinalIgnoreCase);
        return new ReglagesInfogreffe(Exige("Echanges:Infogreffe:CodeNumTransmission"), Exige("Echanges:Infogreffe:TypeFichier"), Exige("Echanges:Infogreffe:Plateforme"),
            Exige("Echanges:Infogreffe:Version"), Exige("Echanges:Infogreffe:CodeDestinataire"), configuration["Echanges:Infogreffe:IdfCft"], codes);
    }

    /// <summary>Les fichiers du dossier de reception de ce greffe ; un nom que personne ne reconnait est rendu a tout greffe actif, pour etre refuse et dit.</summary>
    private IReadOnlyList<(string Chemin, bool Connu)> EnAttente(string greffe, ReglagesInfogreffe reglages)
    {
        var dossier = Exige(CleDossierReception);
        if (!Directory.Exists(dossier)) return [];
        return [.. Directory.EnumerateFiles(dossier, "*.xml", SearchOption.TopDirectoryOnly).Order(StringComparer.OrdinalIgnoreCase)
            .Select(f => (Chemin: f, Greffe: CommandesInfogreffe.GreffeDuFichier(Path.GetFileName(f), reglages.Greffes)))
            .Where(f => f.Greffe is null || string.Equals(f.Greffe, greffe, StringComparison.OrdinalIgnoreCase)).Select(f => (f.Chemin, f.Greffe is not null))];
    }

    public async Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null) return [];
        var charges = new List<string>();
        if (EnAttente(greffe.Code, Reglages()).Count > 0) charges.Add(ChargeRecevoir);
        await using var cn = await commune.OuvrirAsync(ct);
        if (charges.Count > 0 || await FluxEntrants.FluxAIntegrerAsync(cn, CommandesInfogreffe.CodeEdi, greffe.Code, ct)) charges.Add(ChargeIntegrer);
        await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        if (charges.Count > 0 || await PlisInfogreffe.DusAsync(baseGreffe, ct)) charges.Add(ChargePreparer);
        if (charges.Count > 0 || await CommandesInfogreffe.ReponsesDuesAsync(baseGreffe, greffe.Code, DateTime.Now, ct)
            || (await FluxSortants.AReunirAsync(cn, null, CommandesInfogreffe.CodeEdi, [greffe.Code], ct)).Count > 0) charges.Add(ChargeRepondre);
        return charges;
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        try
        {
            if (!EstActif(greffe)) return;
            var reglages = Reglages();
            await using var cn = await commune.OuvrirAsync(ct);
            var erreurs = new List<string>();
            if (element.Charge == ChargeRecevoir) erreurs.AddRange(await RecevoirAsync(cn, greffe, reglages, ct));
            else if (element.Charge is ChargeIntegrer or ChargePreparer or ChargeRepondre)
            {
                await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
                if (element.Charge == ChargeIntegrer)
                {
                    var bilan = await CommandesInfogreffe.IntegrerAsync(cn, baseGreffe, greffe, reglages, numeros, () => DateTime.Now, ct);
                    log.LogInformation("Commandes Infogreffe, greffe {Greffe} : {Servies} servies, {Deposees} déposées à l'écran, {Deja} déjà reçues, {Attente} en attente d'une image",
                        greffe, bilan.Servies, bilan.Deposees, bilan.DejaRecues, bilan.EnAttente);
                    erreurs.AddRange(bilan.Erreurs);
                    if (bilan.Deposees > 0) automate.Lancer(greffe);
                }
                else if (element.Charge == ChargePreparer)
                {
                    var bilan = await PlisInfogreffe.PreparerAsync(baseGreffe, greffe, Path.Combine(Exige(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie), PlisInfogreffe.SousDossier), DateTime.Now, ct);
                    if (bilan.Prets > 0) log.LogInformation("Commandes Infogreffe, greffe {Greffe} : {Prets} plis prêts à imprimer, aucun envoyé", greffe, bilan.Prets);
                    erreurs.AddRange(bilan.Erreurs);
                }
                else
                {
                    await CommandesInfogreffe.RepondreDecideesAsync(cn, baseGreffe, greffe, reglages, DateTime.Now, ct);
                    foreach (var f in await CommandesInfogreffe.ConstruireAsync(cn, commune.OuvrirAsync, greffe, reglages, Exige(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie), DateTime.Now, ct))
                        log.LogInformation("Commandes Infogreffe : {Nom} construit ({Reponses} réponses), déposé dans {Chemin}, non envoyé", f.Nom, f.Reponses, f.Chemin);
                }
            }
            else throw new InvalidOperationException($"Charge inconnue pour {NomTraitement} : « {element.Charge} ».");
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

    /// <summary>Prend chaque fichier du greffe, puis le range : « Traités » (recu, ou deja recu), « Rejetés » (illisible, ou d'un greffe inconnu). Rend ce qui est a dire.</summary>
    public async Task<IReadOnlyList<string>> RecevoirAsync(SqlConnection cn, string greffe, ReglagesInfogreffe reglages, CancellationToken ct)
    {
        var aDire = new List<string>();
        foreach (var (chemin, connu) in EnAttente(greffe, reglages))
        {
            ct.ThrowIfCancellationRequested();
            var nom = Path.GetFileName(chemin);
            var rejete = !connu;
            if (!connu) aDire.Add($"Impossible de récupérer le code du greffe de destination du fichier {nom} : aucun greffe déclaré n'a ces codes Extelia.");
            else
            {
                var bilan = await CommandesInfogreffe.RecevoirAsync(cn, greffe, nom, await File.ReadAllBytesAsync(chemin, ct), chemin, DateTime.Now, ct);
                if (bilan.DejaRecu) log.LogInformation("Commandes Infogreffe : {Nom} déjà reçu (fichier {Id}), rien n'est refait", nom, bilan.IdFichier);
                aDire.AddRange(bilan.MisDeCote);
                if (bilan.Erreur is not null) aDire.Add(bilan.Erreur);
                rejete = bilan.Erreur is not null;
            }
            var rangement = Path.Combine(Path.GetDirectoryName(chemin)!, rejete ? DossierRejetes : DossierTraites);
            Directory.CreateDirectory(rangement);
            var destination = Path.Combine(rangement, nom);
            File.Move(chemin, File.Exists(destination) ? destination + "." + Guid.NewGuid().ToString("N") : destination);
        }
        return aDire;
    }
}

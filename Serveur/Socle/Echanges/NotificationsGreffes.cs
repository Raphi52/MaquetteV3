using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES NOTIFICATIONS RECUES DES AUTRES GREFFES (EdiNotification de RIG v2, lot 15 du plan-9ec7f16d). Un zip porte un XML (DEMAT_NOTIF_XML,
/// V2013.01) et les pieces de une a n notifications, chacune pour un greffe :
///   - recevoir (NotificationSESEdiEntrant.TraiterFichier) : un flux par notification, aiguille « NOTIFICATIONS_RCS » ou « NOTIFICATIONS_JUD »
///     selon ses evenements (PCL et PCS : procedures collectives) ;
///   - integrer celles du registre (NotificationSESRCS.NotificationIntegrerRig) : l'affaire « Notif via EDI », la demande du processus que
///     disent le destinataire et les evenements, la ligne DEMAT_NOTIF, ses fichiers.
/// Les judiciaires et les reponses des autres greffes : NotificationsReponses. Les notres : NotificationsEmises.
/// </summary>
public static class NotificationsGreffes
{
    /// <summary>La référence de la formalité de l'autre greffe et le SIREN que porte la notification dont cette demande est née ; null : elle n'est pas née d'une notification.</summary>
    internal static async Task<(string Reference, string Siren)?> FormaliteRecueAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) DMTNTF_REFERENCE_FORMALITE, ISNULL(DMTNTF_SIREN, '') FROM v2.DEMAT_NOTIF WHERE DMTNTF_ID_DMND = @d AND DMTNTF_REFERENCE_FORMALITE > '' ORDER BY DMTNTF_ID_DMTNTF DESC",
            ct, new SqlParameter("@d", idDemande));
        return await r.ReadAsync(ct) ? (r.GetString(0), r.GetString(1)) : null;
    }

    public const string Reception = "NOTIFICATIONS", Rcs = "NOTIFICATIONS_RCS", Judiciaire = "NOTIFICATIONS_JUD", CleGreffes = "Echanges:Notifications:Greffes";

    /// <summary>Le processus des notifications que rien ne qualifie : la demande reste « arrivee » (A), a traiter par l'agent.</summary>
    public const string SansProcessus = "NOTIF_EDI";

    private static readonly string[] SeulementPhysique = ["DEI", "NOM", "MEI", "PSE", "REI", "TEM", "TES", "TRE"],
        SeulementMorale = ["DEN", "DI1", "DI2", "FJU", "ISA", "PLU", "RAF", "RSA", "RTP", "SIG", "TEF", "TRS", "TSM", "TSS", "UNI"];

    /// <summary>Un evenement notifie et le sort de l'activite (R radiation, M...), « Aucun » s'il n'est pas dit.</summary>
    public sealed record Evenement(string Code, string? Sort)
    {
        public override string ToString() => $"({Code}, {(string.IsNullOrEmpty(Sort) ? "Aucun" : Sort)})";
    }

    /// <summary>NotificationSESRCS._GetCodeProcFromEvtList : ce que la notification demande au dossier, par le destinataire vise (SIE le siege, ASI
    /// l'ancien siege, SEC un secondaire) et la liste des evenements.</summary>
    public static string Processus(string destinataire, IReadOnlyList<Evenement> evenements, string typeRcs)
    {
        if (evenements.Count == 0) return SansProcessus;
        bool A(params string[] codes) => evenements.Any(e => codes.Contains(e.Code));
        if (destinataire == "SIE") return A("RRO") ? "MOF" : "MY";
        // Un evenement de personne physique sur un dossier de personne morale, ou l'inverse : une anomalie, laissee a l'agent.
        if (destinataire is not ("ASI" or "SEC") || (typeRcs is "A1" or "A2" ? A(SeulementMorale) : A(SeulementPhysique))) return SansProcessus;
        if (destinataire == "ASI")
            return A("TES", "TSS") ? "RY" : A("TSM", "TEM") && typeRcs.EndsWith('1') ? $"M{typeRcs}{typeRcs[0]}2" : SansProcessus;
        if (typeRcs.EndsWith('1')) return SansProcessus;
        if (A("RRO")) return "MOF";
        if (A("RAF", "RAP", "RPO", "RTP") || evenements.Any(e => e.Sort is "R" or "M" && EstUnTransfert(e.Code))) return "RY";
        return typeRcs is "A2" or "B2" or "C2" or "D2" ? "M" + typeRcs : SansProcessus;
    }

    // Le sort de l'activite n'a de sens que pour un transfert ou une cessation d'exploitation.
    private static bool EstUnTransfert(string code) => code is "TEM" or "TES" or "TSS" or "TSM" or "TPE";

    private static readonly string[] CodesEdi = [Rcs, Judiciaire, NotificationsReponses.Rcs, NotificationsReponses.Judiciaire];

    /// <summary>Un sous-dossier par sorte de zip : les notifications des autres greffes, leurs reponses aux notres.</summary>
    public static IEnumerable<string> Attente(string dossier) => new[] { Reception, NotificationsReponses.Reception }.Select(d => Path.Combine(dossier, d)).Where(Directory.Exists)
        .SelectMany(d => Directory.EnumerateFiles(d, "*.zip").Order(StringComparer.OrdinalIgnoreCase));

    public static async Task<bool> EnAttenteAsync(SqlConnection cn, string greffe, CancellationToken ct)
    {
        foreach (var code in CodesEdi)
            if (await FluxEntrants.FluxAIntegrerAsync(cn, code, greffe, ct)) return true;
        return false;
    }

    internal static string? T(XElement? e, string champ) => e?.Element(champ)?.Value;

    internal static List<Evenement> Evenements(XElement notification)
        => [.. notification.Elements("typeNotification").Where(t => !string.IsNullOrEmpty(T(t, "evenement"))).Select(t => new Evenement(T(t, "evenement")!, T(t, "sortActivite")))];

    // ------------------------------------------------------------------------------------------------ RECEVOIR

    /// <summary><paramref name="estActif"/> : la V3 recoit-elle les notifications de ce greffe ? Un zip qui vise aussi un greffe reste a RIG v2 est
    /// refuse en entier, et le dit : le partager perdrait la part de l'autre.</summary>
    public static async Task<BilanReceptionDemat> RecevoirAsync(SqlConnection commune, string dossier, string nom, byte[] zip, string? origine, Func<string, bool> estActif, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("SELECT TOP (1) 1 FROM edi.FichierEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @c AND Nom = @n AND Etat IN (1, 2)", commune, tx))
        {
            deja.Parameters.AddWithValue("@c", dossier);
            deja.Parameters.AddWithValue("@n", nom);
            if (await deja.ExecuteScalarAsync(ct) is not null) return new(nom, null, 0, "Notifications déjà reçues.");
        }
        var id = await FluxEntrants.InscrireFichierAsync(commune, tx, dossier, nom, "ZIP", zip, EtatsFichierEntrant.Recu, DateTime.Now, origine, null, null, ct);
        try
        {
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            var descriptif = archive.Entries.Where(e => e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
            if (descriptif.Count != 1) throw new InvalidDataException("Un seul fichier XML est attendu dans le zip.");
            var octets = InpiFormalites.Extraire(archive, descriptif[0].FullName);
            using var lecteur = XmlReader.Create(new MemoryStream(octets), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            var racine = XElement.Load(lecteur);
            var notifications = racine.Elements("notification").ToList();
            var reponses = dossier == NotificationsReponses.Reception;
            if (racine.Name != (reponses ? "NI_ARREP" : "DEMAT_NOTIF_XML") || notifications.Count == 0) throw new InvalidDataException("Aucune notification dans le fichier.");
            var autres = notifications.Select(n => T(n.Element("identificationNotification"), reponses ? "codeGreffeEmetteur" : "codeGreffeDestinataire") ?? "?").Distinct().Where(g => !estActif(g)).ToList();
            if (autres.Count > 0) throw new InvalidDataException($"Notification pour un greffe que la V3 ne reçoit pas : {string.Join(", ", autres)}.");
            if (reponses) await NotificationsReponses.InscrireAsync(commune, tx, id, racine, notifications, archive, ct);
            else foreach (var n in notifications)
            {
                var codes = Evenements(n).Select(e => e.Code).Distinct().ToList();
                var judiciaires = codes.Count(c => c is "PCL" or "PCS");
                string? erreur = codes.Count == 0 ? "La notification ne contient aucun évènement."
                    : judiciaires > 0 && judiciaires != codes.Count ? "La notification contient des évènements RCS et JUD." : null;
                await InscrireAsync(commune, tx, id, judiciaires > 0 ? Judiciaire : Rcs, T(n.Element("identificationNotification"), "codeGreffeDestinataire")!, racine, n, archive, erreur, ct);
            }
            await FluxEntrants.FinirFichierAsync(commune, tx, id, EtatsFichierEntrant.Traite, null, DateTime.Now, octets, descriptif[0].Name, ct);
            await tx.CommitAsync(ct);
            return new(nom, id, notifications.Count, null);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException)
        {
            var motif = e is InvalidDataException ? e.Message : "XML illisible.";
            await FluxEntrants.FinirFichierAsync(commune, tx, id, EtatsFichierEntrant.ErreurTraitement, motif, DateTime.Now, null, null, ct);
            await tx.CommitAsync(ct);
            return new(nom, null, 0, motif);
        }
    }

    /// <summary>Un flux par notification, dans la meme enveloppe (NotificationXmlSES), et ses pieces.</summary>
    internal static async Task InscrireAsync(SqlConnection commune, SqlTransaction tx, int fichier, string codeEdi, string greffe, XElement racine, XElement n, ZipArchive archive,
        string? erreur, CancellationToken ct)
    {
        var seule = new XElement(racine.Name, racine.Attributes(), racine.Elements().Where(e => e.Name != "notification"), n);
        var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, codeEdi, greffe, "XML", DematActes.Octets(seule), null, null, DateTime.Now, ct);
        foreach (var (nom, type) in n.Elements("documentJoint").Select(d => (T(d, "nomFichier") ?? "", T(d, "typeDocument"))))
            if (archive.GetEntry(nom) is not null) await FluxEntrants.AjouterPieceAsync(commune, tx, flux, nom, "PDF", type, InpiFormalites.Extraire(archive, nom), DateTime.Now, ct);
            else erreur ??= $"Impossible de trouver la pièce jointe {nom} dans le fichier ZIP";
        if (erreur is not null) await FluxEntrants.ModifierFluxAsync(commune, tx, flux, EtatsFluxEntrant.ErreurIntegration, null, erreur, ct);
    }

    // ------------------------------------------------------------------------------------------------ INTEGRER

    internal sealed record Dossier(int Id, string NumeroGestion, string TypeRcs, string? Denomination, string? Personne);

    public static async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection greffe, string codeGreffe, string dossierPieces, DistributeurNumeros numeros, CancellationToken ct)
    {
        var erreurs = new List<string>();
        var aFaire = new List<FluxEntrantAIntegrer>();
        foreach (var code in CodesEdi) aFaire.AddRange(await FluxEntrants.AIntegrerAsync(commune, code, codeGreffe, ct));
        foreach (var flux in aFaire)
        {
            var maintenant = DateTime.Now;
            var crees = new List<string>();
            var (etat, reference, id, erreur) = (EtatsFluxEntrant.Integre, flux.Reference, (int?)null, (string?)null);
            await using var tx = (SqlTransaction)await greffe.BeginTransactionAsync(ct);
            var g = new GesteEnCours(greffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
                new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), maintenant, numeros);
            try
            {
                (id, reference) = flux.CodeEdi switch
                {
                    Rcs => await CreerAsync(g, flux, dossierPieces, crees, ct),
                    Judiciaire => await NotificationsReponses.JudiciaireAsync(g, flux, ct),
                    NotificationsReponses.Rcs => await NotificationsReponses.ReponseRcsAsync(commune, g, flux, dossierPieces, crees, ct),
                    _ => await NotificationsReponses.ReponseJudAsync(commune, g, flux, ct)
                };
                await tx.CommitAsync(ct);
            }
            catch (Exception e)
            {
                await tx.RollbackAsync(CancellationToken.None);
                foreach (var chemin in crees) File.Delete(chemin);
                if (e is not (SqlException or IOException or InvalidOperationException or UnauthorizedAccessException or InvalidDataException or XmlException)) throw;
                (etat, id, erreur) = (EtatsFluxEntrant.ErreurIntegration, null, e switch
                {
                    SqlException sql => $"Écriture de la notification impossible (SQL {sql.Number}).",
                    IOException or UnauthorizedAccessException => "Dépôt des pièces impossible.",
                    _ => e.Message
                });
                erreurs.Add($"Notification, flux {flux.Id} : {erreur}");
            }
            await FluxEntrants.FinirFluxAsync(commune, flux.Id, etat, id, reference, erreur, maintenant, ct);
        }
        return erreurs;
    }

    private static async Task<(int Id, string Reference)> CreerAsync(GesteEnCours g, FluxEntrantAIntegrer flux, string racine, List<string> crees, CancellationToken ct)
    {
        var n = Notification(flux);
        var (siren, identifiant, emetteur) = Identite(n);
        if (await DejaAsync(g, identifiant, emetteur, siren, "RCS", ct) is int deja) return (deja, flux.Reference ?? "");
        var (dossier, trouves) = await DossierAsync(g, siren, ct);
        var evenements = Evenements(n);
        var destinataire = T(n, "typeDestinataire") ?? "";
        var processus = dossier is null ? SansProcessus : Processus(destinataire, evenements, dossier.TypeRcs);
        var morale = n.Element("dossier")?.Element("personneMorale");
        var physique = n.Element("dossier")?.Element("personnePhysique");
        var nom = "Notification " + (dossier is null ? morale is not null ? T(morale, "denomination") : T(physique, "nom") + T(physique, "prenoms") : dossier.Personne ?? dossier.Denomination);
        var etat = processus == SansProcessus ? "A" : CreationV2.EtatQualifiee;
        var (demande, refus) = await CreationV2.CreerDemandeAsync(g, processus, etat, ct);
        if (demande is null) throw new InvalidOperationException(refus);
        var (_, motif) = await CreationV2.EnregistrerDemandeAsync(g, demande.Id, processus, CreationV2.EtatSortieDeCreation(etat), ct);
        if (motif is not null) throw new InvalidOperationException(motif);
        await g.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = 'Notif via EDI ' WHERE AFFRE_ID_AFFRE = @a", ct, new SqlParameter("@a", demande.IdAffaire));
        await g.EcrireAsync($"""
            UPDATE rcs.Demande SET Nom = @nom, NumeroIndicatif = @gestion, EstArriveeSaisie = 1, EstEnCours = 0 WHERE Id = @id;{DemandesRcs.Lier("IdDossier", "@dossier", "@id")}
            """, ct, new SqlParameter("@nom", FluxEntrants.Couper(nom, 255)), new SqlParameter("@gestion", (object?)dossier?.NumeroGestion ?? DBNull.Value),
            new SqlParameter("@dossier", (object?)dossier?.Id ?? DBNull.Value), new SqlParameter("@id", demande.Id));
        var id = await LigneAsync(g, n, "RCS", dossier?.NumeroGestion, demande.Id, ct);
        foreach (var piece in flux.Pieces)
            await g.InsererAsync("v2.DEMAT_NOTIF_FICHIERS", "DTNFIC_ID_DTNFIC", new Dictionary<string, object?>
            { ["DTNFIC_ID_DMTNTF"] = id, ["DTNFIC_NOM_FICHIER"] = piece.Nom, ["DTNFIC_TYPE_DOCUMENT"] = piece.Reference }, ct);
        await DeposerAsync(racine, flux, Reception, id, crees, ct);
        var reference = new ParametresV2().Fixer("GreffeEmetteur", emetteur).Fixer("Demande", demande.Numero)
            .Fixer("NumGestion", Gestion(dossier, trouves))
            .Fixer("Siren", siren).Fixer("TypeDesti", destinataire).Fixer("CodeProcessus", processus).Fixer("Evenements", string.Join(" - ", evenements));
        if ((morale is not null ? T(morale, "denomination") : T(physique, "nom")) is { Length: > 0 } deno) reference.Fixer("Deno", deno);
        return (id, reference.ToString());
    }

    internal static XElement Notification(FluxEntrantAIntegrer flux)
        => XElement.Load(new MemoryStream(flux.Flux!)).Element("notification") ?? throw new InvalidDataException("Notification absente.");

    internal static (string Siren, string Identifiant, string Emetteur) Identite(XElement n)
    {
        var i = n.Element("identificationNotification");
        return (T(n.Element("dossier"), "siren") ?? "", T(i, "identifiant") ?? "", T(i, "codeGreffeEmetteur") ?? "");
    }

    // Evry et Pontoise : leur code des echanges n'est pas celui des greffes (NotificationIntegrerRig), dans les deux sens.
    internal static string GreffeRig(string echange) => echange switch { "7801" => "9101", "7802" => "9501", _ => echange };
    internal static string GreffeEchange(string rig) => rig switch { "9101" => "7801", "9501" => "7802", _ => rig };

    internal static string Gestion(Dossier? dossier, int trouves)
        => trouves switch { 1 => dossier!.NumeroGestion, 0 => "Aucun numéro de gestion trouvé", _ => trouves + " numéros de gestion trouvés" };

    /// <summary>La notification deja ecrite dans le greffe : une coupure entre les deux bases l'a laissee « a integrer ». <paramref name="type"/> : « RCS », ou « PC » pour PCL et PCS.</summary>
    internal static async Task<int?> DejaAsync(GesteEnCours g, string identifiant, string emetteur, string siren, string type, CancellationToken ct)
    {
        await using var r = await g.LireAsync("""
            SELECT TOP (1) n.DMTNTF_ID_DMTNTF FROM v2.DEMAT_NOTIF n WITH (UPDLOCK, HOLDLOCK)
            WHERE n.DMTNTF_IDENTIFIANT = @i AND n.DMTNTF_CODE_GREFFE_EMETTEUR = @e AND n.DMTNTF_SIREN = @s AND n.DMTNTF_TYPE_NOTIF LIKE @t + '%'
            """, ct, new SqlParameter("@i", identifiant), new SqlParameter("@e", GreffeRig(emetteur)), new SqlParameter("@s", siren), new SqlParameter("@t", type));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    internal static Task<int> LigneAsync(GesteEnCours g, XElement n, string type, string? gestion, int? demande, CancellationToken ct)
    {
        var (siren, identifiant, emetteur) = Identite(n);
        return g.InsererAsync("v2.DEMAT_NOTIF", "DMTNTF_ID_DMTNTF", new Dictionary<string, object?>
        {
            ["DMTNTF_DATE_CREATION"] = g.Maintenant, ["DMTNTF_ETAT_TRAITEMENT"] = DematComptesAnnuels.EtatDematIntegre, ["DMTNTF_ID_DMND"] = demande, ["DMTNTF_TYPE_NOTIF"] = type,
            ["DMTNTF_CODE_IDENTIFIANT"] = siren, ["DMTNTF_SIREN"] = siren, ["DMTNTF_TEXTE_MENTION"] = T(n, "texteMention"), ["DMTNTF_NUM_GESTION"] = gestion,
            ["DMTNTF_IDENTIFIANT"] = identifiant, ["DMTNTF_REFERENCE_FORMALITE"] = T(n, "referenceFormalite"), ["DMTNTF_CODE_GREFFE_EMETTEUR"] = GreffeRig(emetteur)
        }, ct);
    }

    /// <summary>Les pieces et le XML du flux, ranges sous l'identifiant de la ligne (SetFichierNotif, SetFichierNotifCT). <paramref name="crees"/> : a effacer si le geste echoue.</summary>
    internal static async Task DeposerAsync(string racine, FluxEntrantAIntegrer flux, string dossier, int id, List<string> crees, CancellationToken ct)
    {
        var numero = id.ToString("D10", CultureInfo.InvariantCulture);
        var rangement = Directory.CreateDirectory(Path.Combine(racine, flux.CodeGreffe, dossier, numero)).FullName;
        foreach (var (nom, octets) in flux.Pieces.Select(p => (p.Nom, p.Contenu)).Append((numero + ".xml", flux.Flux!)))
        {
            var chemin = Path.Combine(rangement, Path.GetFileName(nom));
            crees.Add(chemin);
            await File.WriteAllBytesAsync(chemin, octets, ct);
        }
    }

    // NotificationSES.GetDossierRCS : un seul dossier vivant de ce SIREN, sinon aucun ; le nombre trouve va dans la reference.
    internal static async Task<(Dossier? Seul, int Trouves)> DossierAsync(GesteEnCours g, string siren, CancellationToken ct)
    {
        var lus = new List<Dossier>();
        await using var r = await g.LireAsync("""
            SELECT d.Id, RTRIM(d.NumeroGestion), RTRIM(d.TypeRcs), (SELECT TOP (1) p.Denomination FROM rcs.InscritMoral p WHERE p.IdDossier = d.Id),
                RTRIM(i.Civilite), RTRIM(i.Prenom), RTRIM(i.NomUsage), RTRIM(i.Patronyme)
            FROM rcs.Dossier d LEFT JOIN rcs.InscritPhysique i ON i.IdDossier = d.Id
            WHERE d.Genre = 'Rcs' AND d.Siren = @s AND d.DateRadiation IS NULL AND d.TypeRcs <> 'AC' ORDER BY d.DateImmatriculation DESC, d.Id DESC
            """, ct, new SqlParameter("@s", siren));
        while (await r.ReadAsync(ct))
        {
            string S(int i) => r.IsDBNull(i) ? "" : r.GetString(i);
            lus.Add(new(r.GetInt32(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), S(7) == "" ? null : $"{S(4)} {S(5)} {S(6)}"));
        }
        return (lus.Count == 1 ? lus[0] : null, lus.Count);
    }
}

using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES ACTES DEPOSES A L'INPI (EDI INPI_DAS) ET LEURS REGULARISATIONS (INPI_DAS_MAJ), lot 15 du plan-9ec7f16d : 2 240 actes depuis 2025.
/// La V2 : EdiInpiDas.TraiterFichier (le zip « 3801_DAS_238020.zip » devient un flux et ses pieces) puis FluxGeneriqueDas.IntegrerRigInpiDas
/// (l'affaire « DAS Demat », la demande DAS qualifiee -- « M » + type du dossier pour une liasse « B », l'occultation, FDDA 18175 --, la
/// ligne DEMAT_DAS avec ses XML fonctionnel et de paiement, les pieces). Une regularisation ajoute une ligne DEMAT_MAJFO et ses pieces neuves ;
/// recue sur une demande close, elle est annulee mais gardee. Aucune recuperation ni acquittement ici : voir InpiConnecteur.cs.
/// </summary>
public static class DematActes
{
    public const string Code = "INPI_DAS", Maj = "INPI_DAS_MAJ", CleGreffes = "Echanges:InpiActes:Greffes";
    private const string Das = "das_inpi.xml", Json = "das_inpi_json_complet.json", Acte = "acte_deposit.xml", Catalogue = DematComptesAnnuels.FichierPieces;

    // CODE_EVENEMENT_RCS de la V2 (R_CODEEVENEM_CODE_DEPOT_ACTE_INPI, R_CODEEVENEM_INFOGREFFE_RECEP, libelle), nomenclature nationale que le modele
    // cible n'a pas gardee (ReglesRegistre.cs) : lue dans RIG_DEV le 23/12/2026. Un evenement sans code Infogreffe (APAC) n'est pas ecrit.
    private static readonly (string Inpi, string Nature, string Libelle)[] Decisions =
    [
        ("1", "4404", "Modification d'une déclaration d'affectation du patrimoine "), ("2", "APPACTh", "Apport partiel d'actif (fusion/scission)"),
        ("5", "CESSPARh", "Cession de parts"), ("7", "FUSIONPh", "Projet de fusion"), ("8", "FUSIONTPh", "Projet de fusion transfrontalière"),
        ("8", "FUSIONTPh", "Projet de transformation transfrontalière"), ("9", "INFCONJh", "Information donnée au conjoint commun en biens"),
        ("11", "FJh", "Modification de la forme juridique"), ("12", "SCISSPh", "Projet de scission"), ("13", "DONACh;DONAPARh;DONAPh;DONATh", "Donation"),
        ("14", "MODSTAh", "Modification des statuts"), ("15", "MEMBh;RENMANDh;DGXBh;VPBh;DIROPBh;CSVPBh", "Renouvellement de mandat"),
        ("16", "REFUAPPh", "Non approbation des comptes"), ("18", "RAPPLIQh", "Rapport du liquidateur (Art 237-25)"),
    ];

    // ABREGE_PIECE.R_ABREGEPIEC_INFOGREFFE_RECEP : egal au code d'emission que garde rcs.TypeActe, sauf ces actes (RIG_DEV, 23/12/2026 ; leur
    // variante « CONF », confidentielle, porte le meme code).
    private static readonly Dictionary<string, string> CodesRecus = new()
    {
        ["ACNR"] = "", ["RATR"] = "", ["RIMPO"] = "", ["ANOT"] = "ACTNOh;ACTNOVh", ["RAPP"] = "RZh;RAPPEXPh;RCCONSh", ["STMJ"] = "STAJh;STAPMDIRh",
        ["AVEN"] = "AVENANh;PRTRSCIVh;DECPREVh;PVAVh;DECASSUVh;PVAGOEXVh;PVAGAVh;ACSSPRVh;ACAUTHVh;PVCAVh;PVCSVh;PVAGMVh;DECASSZVh",
    };

    public static IEnumerable<string> Attente(string dossier, string greffe)
        => from e in new[] { (Edi: Code, Motif: greffe + "_DAS_*.zip"), (Edi: Maj, Motif: greffe + "_DAS_MAJ_*.zip") }
           let chemin = Path.Combine(dossier, e.Edi)
           where Directory.Exists(chemin)
           from fichier in Directory.EnumerateFiles(chemin, e.Motif).Order(StringComparer.OrdinalIgnoreCase)
           select fichier;

    public static async Task<bool> EnAttenteAsync(SqlConnection cn, string greffe, CancellationToken ct)
        => await FluxEntrants.FluxAIntegrerAsync(cn, Code, greffe, ct) || await FluxEntrants.FluxAIntegrerAsync(cn, Maj, greffe, ct);

    // ------------------------------------------------------------------------------------------------ RECEVOIR

    /// <summary>Le zip recu devient un flux et ses pieces (EdiInpiDas.TraiterFichier) ; un depot deja recu n'est pas repris, une regularisation
    /// peut porter plusieurs fois le meme nom (Inpi.CheckCreateFicent) mais pas deux fois les memes octets.</summary>
    public static async Task<BilanReceptionDemat> RecevoirAsync(SqlConnection commune, string greffe, string code, string nom, byte[] zip, string? origine,
        CancellationToken ct)
    {
        if (code is not (Code or Maj)) throw new ArgumentOutOfRangeException(nameof(code));
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("""
            SELECT TOP (1) 1 FROM edi.FichierEntrant f WITH (UPDLOCK, HOLDLOCK) WHERE f.CodeEdi = @code AND f.Nom = @nom AND f.Etat IN (1, 2)
              AND (@code = 'INPI_DAS' OR f.Contenu = @zip) AND EXISTS (SELECT 1 FROM edi.FluxEntrant e WHERE e.IdFichier = f.Id AND e.Etat IN (1, 2))
            """, commune, tx))
        {
            deja.Parameters.AddWithValue("@code", code);
            deja.Parameters.AddWithValue("@nom", nom);
            deja.Parameters.Add("@zip", SqlDbType.VarBinary, -1).Value = zip;
            if (await deja.ExecuteScalarAsync(ct) is not null) return new(nom, null, 0, "Acte INPI déjà reçu.");
        }
        var id = await FluxEntrants.InscrireFichierAsync(commune, tx, code, nom, "ZIP", zip, EtatsFichierEntrant.Recu, DateTime.Now, origine, null, null, ct);
        try
        {
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            var octets = InpiFormalites.Extraire(archive, Das);
            var das = Depot.Lire(octets);
            if (nom != $"{greffe}_DAS_{(code == Maj ? "MAJ_" : "")}{das.Id}.zip") throw new InvalidDataException("Destination ou identifiant du nom de fichier incorrect.");
            if (das.Centre is { Length: > 0 } centre && centre != "G" + greffe) throw new InvalidDataException("Mauvaise destination du dépôt INPI.");
            if (string.IsNullOrEmpty(das.T("referenceMandataire"))) throw new InvalidDataException("La référence du mandataire est manquante dans « acteDeposit ».");
            var pieces = new List<PieceEntrante> { new(0, Das, "XML", "XML-TECHNIQUE", octets) };
            if (archive.GetEntry(Json) is not null)
            {
                var json = InpiFormalites.Extraire(archive, Json);
                using (JsonDocument.Parse(json)) pieces.Add(new(0, Json, "TXT", null, json));
            }
            pieces.Add(new(0, Acte, "XML", "XML-FONCTIONNEL", InpiFormalites.Extraire(archive, Acte)));
            var catalogue = InpiFormalites.Extraire(archive, Catalogue);
            pieces.Add(new(0, Catalogue, "XML", "XML-METADATA", catalogue));
            pieces.AddRange(InpiFormalites.PiecesDuCatalogue(archive, catalogue));
            var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, id, code, greffe, "XML", null, null, das.Reference().ToString(), DateTime.Now, ct);
            foreach (var p in pieces) await FluxEntrants.AjouterPieceAsync(commune, tx, flux, p.Nom, p.Type, p.Reference, p.Contenu, DateTime.Now, ct);
            await FluxEntrants.FinirFichierAsync(commune, tx, id, EtatsFichierEntrant.Traite, null, DateTime.Now, octets, Das, ct);
            await tx.CommitAsync(ct);
            return new(nom, id, 1, null);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or JsonException)
        {
            var motif = e is InvalidDataException ? e.Message : "XML ou JSON illisible.";
            await FluxEntrants.FinirFichierAsync(commune, tx, id, EtatsFichierEntrant.ErreurTraitement, motif, DateTime.Now, null, null, ct);
            await tx.CommitAsync(ct);
            return new(nom, null, 0, motif);
        }
    }

    private sealed record Depot(int Id, string? Centre, XElement Racine, XElement Acte)
    {
        public static Depot Lire(byte[] xml)
        {
            using var lecteur = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            var racine = XElement.Load(lecteur);
            if (racine.Name != "DasInpi" || DematComptesAnnuels.Sous(racine, "acteDeposit") is not { } acte
                || !int.TryParse(DematComptesAnnuels.Fils(racine, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                throw new InvalidDataException("Dépôt d'acte illisible.");
            return new(id, DematComptesAnnuels.Fils(DematComptesAnnuels.Sous(racine, "partnerCenter"), "code"), racine, acte);
        }

        public string? T(string champ) => DematComptesAnnuels.Fils(Acte, champ);

        /// <summary>« A… » : un acte ; « B… » : une occultation, traitee comme une modification (FDDA 18175).</summary>
        public string Liasse => T("liasseNumber") ?? throw new InvalidDataException("Numéro de liasse absent.");

        public int? Montant => DematComptesAnnuels.Sous(Acte, "greffesCarts") is { } p && int.TryParse(DematComptesAnnuels.Fils(p, "total"), out var t) ? t : null;

        public ParametresV2 Reference()
        {
            var p = new ParametresV2().Fixer("IdRequest", Id.ToString(CultureInfo.InvariantCulture)).Fixer("NumLiasse", Liasse).Fixer("Siren", T("siren"))
                .Fixer("Deno", string.IsNullOrEmpty(T("companyName")) ? T("referenceMandataire") : T("companyName"));
            return string.IsNullOrEmpty(T("numNat")) ? p : p.Fixer("NumNational", T("numNat"));
        }
    }

    // ------------------------------------------------------------------------------------------------ INTEGRER

    private sealed record DemandeDuDepot(int Id, int? Affaire, int Das, string Numero, string? Nom, string Etat);

    public static async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection greffe, string codeGreffe, string dossierPieces,
        DistributeurNumeros numeros, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var code in new[] { Code, Maj })
        foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, code, codeGreffe, ct))
        {
            var reference = new ParametresV2(flux.Reference);
            var maintenant = DateTime.Now;
            var (etat, erreur) = (EtatsFluxEntrant.Integre, (string?)null);
            DemandeDuDepot? demande = null;
            var crees = new List<string>();
            await using var tx = (SqlTransaction)await greffe.BeginTransactionAsync(ct);
            var geste = new GesteEnCours(greffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
                new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), maintenant, numeros);
            try
            {
                var das = Depot.Lire(flux.Piece(Das)!.Contenu);
                demande = await RetrouverAsync(geste, das.Id, ct);
                var creation = demande is null;
                // Le greffe a valide mais la base commune n'a pas ete notee (coupure) : ce flux y est deja, on ne finit que lui.
                var deja = demande is not null && await DejaIntegreAsync(geste, demande, das, flux, ct);
                if (demande is null)
                {
                    if (code == Maj) throw new InvalidDataException("Mise à jour sans dépôt d'origine.");
                    if (await DoublonAsync(geste, das.T("numNat"), ct) is { } doublon) throw new InvalidDataException(doublon);
                    demande = await CreerAsync(geste, das, flux, ct);
                }
                else if (!deja)
                {
                    await RegulariserAsync(geste, demande, flux, ct);
                    if (demande.Etat is "V" or "O" or "T")
                    {
                        etat = EtatsFluxEntrant.Annule;
                        erreur = "Motif d'annulation : réception d'une mise à jour d'acte sur une demande validée, refusée ou terminée. Les nouvelles pièces ne sont pas intégrées.";
                    }
                    else if (demande.Etat == "Y") throw new InvalidDataException("Demande en attente de dépôt des pièces.");
                    else if (demande.Affaire is { } affaire && das.Montant is { } total)
                        await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_INPI_MONTANT_TTC = @total WHERE AFFRE_ID_AFFRE = @a", ct,
                            new SqlParameter("@total", total / 100m), new SqlParameter("@a", affaire));
                }
                if (!deja && etat == EtatsFluxEntrant.Integre)
                    await InpiFormalites.DeposerAsync(geste, flux, demande.Das, !creation, dossierPieces, crees, ct, acte: true, occultation: das.Liasse.StartsWith('B'));
                reference.Fixer("CreateDematDas", creation || deja && code == Code ? "Oui" : "Non").Fixer("NumDemande", demande.Numero).Fixer("NomDemande", demande.Nom);
                await tx.CommitAsync(ct);
            }
            catch (Exception e)
            {
                await tx.RollbackAsync(CancellationToken.None);
                foreach (var chemin in crees) File.Delete(chemin);
                if (e is not (SqlException or IOException or InvalidOperationException or UnauthorizedAccessException or InvalidDataException)) throw;
                demande = null;
                (etat, erreur) = (EtatsFluxEntrant.ErreurIntegration, e switch
                {
                    SqlException sql => $"Écriture de l'acte impossible (SQL {sql.Number}).",
                    IOException or UnauthorizedAccessException => "Dépôt des pièces impossible.",
                    _ => e.Message
                });
            }
            if (erreur is not null) erreurs.Add($"Acte INPI, flux {flux.Id} : {erreur}");
            await FluxEntrants.FinirFluxAsync(commune, flux.Id, etat, demande?.Id, reference.ToString(), erreur, maintenant, ct);
        }
        return erreurs;
    }

    private static async Task<DemandeDuDepot?> RetrouverAsync(GesteEnCours g, int id, CancellationToken ct)
    {
        await using var r = await g.LireAsync("""
            SELECT TOP (1) d.Id AS DMND_ID_DMND, d.IdAffaire AS DMND_ID_AFFRE, s.DMTDAS_ID_DMTDAS, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Nom AS DMND_NOM, d.Etat AS DMND_ETAT_DEMANDE
            FROM v2.DEMAT_DAS s WITH (UPDLOCK, HOLDLOCK) JOIN rcs.Demande d ON d.Id = s.DMTDAS_ID_DMND
            WHERE s.DMTDAS_IDREQUEST = @id ORDER BY s.DMTDAS_ID_DMTDAS
            """, ct, new SqlParameter("@id", id.ToString(CultureInfo.InvariantCulture)));
        return await r.ReadAsync(ct) ? new(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.GetInt32(2), r[3].ToString()!.Trim(),
            r.IsDBNull(4) ? null : r[4].ToString()!.Trim(), r[5].ToString()!.Trim()) : null;
    }

    private static async Task<bool> DejaIntegreAsync(GesteEnCours g, DemandeDuDepot demande, Depot das, FluxEntrantAIntegrer flux, CancellationToken ct)
    {
        if (flux.CodeEdi == Code) return true;   // meme identifiant INPI : la V2 ne recoit jamais deux fois un depot (nom de fichier unique)
        await using var r = await g.LireAsync("SELECT 1 FROM v2.DEMAT_MAJFO WHERE MAJFO_ID_DMTDAS = @d AND MAJFO_ID_FLUENT = @f AND MAJFO_SENS = 'E'", ct,
            new SqlParameter("@d", demande.Das), new SqlParameter("@f", flux.Id));
        return await r.ReadAsync(ct);
    }

    // EdiInpiDas.ExistDasAvecNumeroNational (#395).
    private static async Task<string?> DoublonAsync(GesteEnCours g, string? national, CancellationToken ct)
    {
        await using var r = await g.LireAsync("""
            SELECT TOP (1) DMTDAS_IDREQUEST, DMTDAS_DATE_CREATION, DMTDAS_ID_DMTDAS FROM v2.DEMAT_DAS WHERE DMTDAS_NUMERO_NATIONAL_INPI = @n ORDER BY DMTDAS_ID_DMTDAS
            """, ct, new SqlParameter("@n", (object?)national ?? DBNull.Value));
        return await r.ReadAsync(ct) ? $"Le numéro national INPI {national} est déjà associée au DAS d'id request {r[0]} qui a été créé dans RIG le " +
            $"{r.GetDateTime(1).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} (id DEMAT_DAS : {r.GetInt32(2)})" : null;
    }

    private static async Task<DemandeDuDepot> CreerAsync(GesteEnCours g, Depot das, FluxEntrantAIntegrer f, CancellationToken ct)
    {
        var dossier = await DematComptesAnnuels.DossierAsync(g, das.T("siren"), ct);
        var processus = !das.Liasse.StartsWith('B') ? "DAS" : dossier is null ? "MODIF" : "M" + await TypeRcsAsync(g, dossier.Id, ct);
        var nom = dossier is null ? "" : FluxEntrants.Couper($"{dossier.Designation} {das.Id} {das.Liasse}", 255)!;
        var (cree, refus) = await CreationV2.CreerDemandeAsync(g, processus, CreationV2.EtatQualifiee, ct);
        if (cree is null) throw new InvalidOperationException(refus);
        var (_, motif) = await CreationV2.EnregistrerDemandeAsync(g, cree.Id, processus, CreationV2.EtatQualifiee, ct, modeArrivee: "EDI");
        if (motif is not null) throw new InvalidOperationException(motif);
        await g.EcrireAsync("""
            UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = LEFT(@libelle, 70), AFFRE_INPI_MONTANT_TTC = ISNULL(@total, AFFRE_INPI_MONTANT_TTC),
                AFFRE_ID_UTLST_CREATION = (SELECT TOP (1) IdV2 FROM soc.Compte WHERE CompteWindows = @agent ORDER BY Id) WHERE AFFRE_ID_AFFRE = @a
            """, ct, new SqlParameter("@libelle", "DAS Demat " + das.T("companyName")), new SqlParameter("@a", cree.IdAffaire),
            new SqlParameter("@total", SqlDbType.Money) { Value = das.Montant is { } t ? t / 100m : DBNull.Value }, new SqlParameter("@agent", DematComptesAnnuels.AgentEdi));
        await g.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = NULLIF(@nom, ''), DMND_NUM_INDICATIF = @gestion, DMND_ID_DSRCS = @dossier, DMND_ARRIVEE_SAISIE = 1,
               DMND_NUM_LIAISON = @liasse, DMND_EN_COURS = 0, DMND_ETAT_DEMANDE = 'Q',
               DMND_ID_UTLST = (SELECT TOP (1) IdV2 FROM soc.Compte WHERE CompteWindows = @agent ORDER BY Id),
               DMND_NOM_UTILISATEUR = ISNULL((SELECT TOP (1) Nom FROM soc.Compte WHERE CompteWindows = @agent ORDER BY Id), @agent)
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", nom), new SqlParameter("@gestion", (object?)dossier?.NumeroGestion ?? DBNull.Value),
            new SqlParameter("@dossier", (object?)dossier?.Id ?? DBNull.Value), new SqlParameter("@liasse", das.Liasse),
            new SqlParameter("@agent", DematComptesAnnuels.AgentEdi), new SqlParameter("@id", cree.Id));
        var id = await g.InsererAsync("v2.DEMAT_DAS", "DMTDAS_ID_DMTDAS", new Dictionary<string, object?>
        {
            ["DMTDAS_DATE_CREATION"] = g.Maintenant, ["DMTDAS_ETAT_TRAITEMENT"] = DematComptesAnnuels.EtatDematIntegre, ["DMTDAS_CODE_EMETTEUR"] = "J0001",
            ["DMTDAS_NUM_CREFO"] = das.Id.ToString(CultureInfo.InvariantCulture), ["DMTDAS_IDREQUEST"] = das.Id.ToString(CultureInfo.InvariantCulture),
            ["DMTDAS_NUMERO_NATIONAL_INPI"] = das.T("numNat"), ["DMTDAS_SIREN"] = FluxEntrants.Couper(das.T("siren"), 9), ["DMTDAS_NUM_GESTION"] = dossier?.NumeroGestion,
            ["DMTDAS_ID_DMND"] = cree.Id, ["DMTDAS_ARCHIVAGE_ETAT"] = "1",
            ["DMTDAS_XML_FONCTIONNEL"] = await FonctionnelAsync(g, das, f, dossier?.NumeroGestion, ct),
            ["DMTDAS_XML_PAIEMENT"] = DematComptesAnnuels.XmlPaiement(Declarant(das), das.Montant / 100d, das.T("referenceMandataire"), das.T("created")),
            ["DMTDAS_XML_TECHNIQUE"] = Encoding.UTF8.GetString(f.Piece(Das)!.Contenu).TrimStart('\uFEFF')
        }, ct);
        return new(cree.Id, cree.IdAffaire, id, cree.Numero, nom, CreationV2.EtatQualifiee);
    }

    private static async Task<string> TypeRcsAsync(GesteEnCours g, int dossier, CancellationToken ct)
    {
        await using var r = await g.LireAsync("SELECT RTRIM(TypeRcs) FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", dossier));
        await r.ReadAsync(ct);
        return r.GetString(0);
    }

    // FluxGenerique.CreerDematMajfo : meme une regularisation annulee est gardee ; ni emetteur ni XML fonctionnel pour un acte de l'INPI.
    private static async Task RegulariserAsync(GesteEnCours g, DemandeDuDepot demande, FluxEntrantAIntegrer f, CancellationToken ct)
    {
        int ordre;
        await using (var r = await g.LireAsync("SELECT ISNULL(MAX(MAJFO_NUM_ORDRE), 1) + 1 FROM v2.DEMAT_MAJFO WHERE MAJFO_ID_DMTDAS = @d AND MAJFO_SENS = 'E'", ct,
            new SqlParameter("@d", demande.Das)))
        {
            await r.ReadAsync(ct);
            ordre = Convert.ToInt32(r[0], CultureInfo.InvariantCulture);
        }
        await g.InsererAsync("v2.DEMAT_MAJFO", "MAJFO_ID_MAJFO", new Dictionary<string, object?>
        {
            ["MAJFO_ID_DMTDAS"] = demande.Das, ["MAJFO_ID_DMND"] = demande.Id, ["MAJFO_ID_FLUENT"] = f.Id, ["MAJFO_SENS"] = "E", ["MAJFO_DATE_CREATION"] = g.Maintenant,
            ["MAJFO_CLOTUREE"] = false, ["MAJFO_NUM_ORDRE"] = ordre, ["MAJFO_XML_TECHNIQUE"] = Encoding.UTF8.GetString(f.Piece(Das)!.Contenu).TrimStart('\uFEFF')
        }, ct);
    }

    private static XElement? Declarant(Depot das) => DematComptesAnnuels.Sous(DematComptesAnnuels.Sous(das.Acte, "content"), "declarant");

    // FluxGeneriqueDas.RenseignerXmlDmtDas (DMAT_FONCTIONNEL_ACIS). Un acte par piece qui a un type d'acte ; les evenements vont au premier.
    // Le SIREN est ecrit « numeroDeLiasse » : la V2 ne renseigne pas le choix de l'element, le premier l'emporte.
    private static async Task<string> FonctionnelAsync(GesteEnCours g, Depot das, FluxEntrantAIntegrer f, string? gestion, CancellationToken ct)
    {
        static XElement? E(string nom, string? v) => v is null ? null : v == "" ? new XElement(nom) : new XElement(nom, v);
        static string Jour(string? v) => (DematComptesAnnuels.Date(v) ?? DateTime.MinValue).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var types = new List<(string Code, string[] Inpi, string Abrege, string? CodeInfogreffe)>();
        await using (var r = await g.LireAsync("""
            SELECT RTRIM(t.R_TYPEPJCREF_VALEUR), t.R_TYPEPJCREF_INPI_PJ, RTRIM(t.R_TYPEPJCREF_ABREGE_PIECE), a.CodeInfogreffe
            FROM v2.TYPE_PJ_CREFO t LEFT JOIN rcs.TypeActe a ON a.Code = t.R_TYPEPJCREF_ABREGE_PIECE ORDER BY t.R_TYPEPJCREF_VALEUR
            """, ct))
            while (await r.ReadAsync(ct))
                types.Add((r.GetString(0), r[1].ToString()!.Split(';', StringSplitOptions.TrimEntries), r[2].ToString()!, r.IsDBNull(3) ? null : r.GetString(3)));
        var actes = new List<XElement>();
        foreach (var piece in XElement.Parse(Encoding.UTF8.GetString(f.Piece(Catalogue)!.Contenu).TrimStart('\uFEFF')).Elements("Attachment"))
        {
            var genre = DematComptesAnnuels.Fils(piece, "typeDocument") ?? "";
            var type = types.FirstOrDefault(t => t.Inpi.Contains(genre));
            if (type.Code is null) type = types.FirstOrDefault(t => t.Code == genre);
            if (string.IsNullOrWhiteSpace(type.Abrege)) continue;
            var abrege = type.Abrege.EndsWith("CONF", StringComparison.Ordinal) ? type.Abrege[..^4] : type.Abrege;
            actes.Add(new XElement("actes", new XElement("dateActe", Jour(DematComptesAnnuels.Fils(piece, "created"))),
                E("typeActe", CodesRecus.TryGetValue(abrege, out var recu) ? recu : type.CodeInfogreffe ?? "")));
        }
        var codes = DematComptesAnnuels.Sous(DematComptesAnnuels.Sous(DematComptesAnnuels.Sous(das.Acte, "content"), "depotActes"), "codesDepotActes")?.Elements().Select(e => e.Value) ?? [];
        if (actes.Count > 0)
            actes[0].Add(codes.SelectMany(c => Decisions.Where(d => d.Inpi == c)).Select(d => new XElement("decision", new XElement("nature", d.Nature), new XElement("libelle", d.Libelle))));

        var individu = DematComptesAnnuels.Sous(Declarant(das), "individu");
        var personne = DematComptesAnnuels.Sous(individu, "descriptionPersonne");
        return Ecrire(new XElement("DMAT_FONCTIONNEL_ACIS", new XElement("version", "V2015.01"),
            new XElement("identifiantDepot", new XElement("codeGreffe", f.CodeGreffe), E("numeroDeLiasse", das.T("siren"))),
            new XElement("infoEntreprise", individu is not null
                    ? new XElement("personnePhysique", E("nom", DematComptesAnnuels.Fils(personne, "nom")),
                        E("prenom", FluxEntrants.Couper(DematComptesAnnuels.Prenoms(personne) ?? "", 60)))
                    : new XElement("personneMorale", E("denomination", DematComptesAnnuels.Fils(DematComptesAnnuels.Sous(Declarant(das), "entrepriseMandataire"), "denomination"))),
                E("adresseEmail", DematComptesAnnuels.Fils(DematComptesAnnuels.Sous(individu, "contact"), "mail"))),
            new XElement("infoDepot", E("numeroDeGestion", gestion ?? ""), new XElement("dateDeRemise", Jour(das.T("created"))), actes)));
    }

    // AmiSerialisation.SerializeObjetToString(objet, false, true, true).
    internal static string Ecrire(XElement racine) => Encoding.UTF8.GetString(Octets(racine));

    internal static byte[] Octets(XElement racine)
    {
        using var flux = new MemoryStream();
        using (var xml = XmlWriter.Create(flux, new XmlWriterSettings { Indent = true, NewLineChars = "\r\n", Encoding = new UTF8Encoding(false) })) racine.Save(xml);
        return flux.ToArray();
    }
}

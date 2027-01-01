using System.Globalization;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Le corps JSON d'une réponse à l'INPI, dans l'ordre et sous les noms de RIG v2 (InpiForma.Json.cs, InpiDca.Json.cs, InpiDas.Json.cs).</summary>
public static class InpiReponseModele
{
    [DataContract]
    public sealed class PieceJointe
    {
        [DataMember(Order = 1)] public string? nomDocument { get; set; }
        [DataMember(Order = 2)] public string typeDocument { get; set; } = "PJ_111";
        [DataMember(Order = 3)] public string langueDocument { get; set; } = "FR";
        [DataMember(Order = 4)] public string documentBase64 { get; set; } = "";
        [DataMember(Order = 5)] public string documentExtension { get; set; } = "pdf";
    }

    [DataContract]
    public sealed class Validation
    {
        [DataMember(Order = 1)] public string status { get; set; } = InpiReponses.Validee;
        [DataMember(Order = 2)] public string validationObservation { get; set; } = "";
        [DataMember(Order = 3)] public int totalAmountExpected { get; set; }
    }

    [DataContract]
    public sealed class Refus
    {
        [DataMember(Order = 1)] public string status { get; set; } = InpiReponses.Refusee;
        [DataMember(Order = 2)] public List<string> rejectionReasons { get; set; } = [];
        [DataMember(Order = 3)] public List<PieceJointe> piecesJointes { get; set; } = [];
        [DataMember(Order = 4)] public int totalAmountExpected { get; set; }
        [DataMember(Order = 5)] public int rejectionFeeAmount { get; set; }
        [DataMember(Order = 6)] public string? montantsObligatoiresBase64 { get; set; }
    }

    [DataContract]
    public sealed class Motif
    {
        [DataMember(Order = 1)] public string? type { get; set; }
        [DataMember(Order = 2)] public string? observation { get; set; }
        [DataMember(Order = 5)] public int totalAmountExpected { get; set; }
        [DataMember(Order = 6)] public int regularizationFeeAmount { get; set; }
    }

    /// <summary>Trois noms pour la même demande visée, un par genre de dépôt : les deux autres ne s'écrivent pas.</summary>
    [DataContract]
    public sealed class Reclamation
    {
        [DataMember(Order = 1)] public List<Motif> regularizationObjects { get; set; } = [];
        [DataMember(Order = 2, EmitDefaultValue = false)] public string? validationRequest { get; set; }
        [DataMember(Order = 2, EmitDefaultValue = false)] public string? annualAccountValidationRequest { get; set; }
        [DataMember(Order = 2, EmitDefaultValue = false)] public string? acteDepositValidationRequest { get; set; }
        [DataMember(Order = 3)] public List<PieceJointe> piecesJointes { get; set; } = [];
    }
}

/// <summary>Un genre de dépôt de l'INPI : sa table, ses colonnes et le droit de chaque motif (CODE_MOTIF_INPI).</summary>
internal sealed record GenreReponse(string Edi, string Nom, string Table, string Id, string Demande, string Filtre, string Requete, string National, string? Liasse, string Etat,
    string Suivi, string Lien, string Objet, string Racine, string Droit)
{
    public static readonly GenreReponse[] Tous =
    [
        new("INPI_FORMA", "formalité", "v2.DEMAT_LIASSE_CFE", "DMTLCF_ID_DMTLCF", "DMTLCF_ID_DMND",
            "x.DMTLCF_ORIGINE = 'INPI_FORMA' AND x.DMTLCF_ETAT_TRAITEMENT <> '10' AND d.CodeFonction NOT IN ('DAS', 'DASNI', 'DASBEN') AND a.Id IS NOT NULL",
            "DMTLCF_NUM_CREFO", "DMTLCF_NUMERO_NATIONAL_INPI", "DMTLCF_NUM_LIAISON_EMETTEUR", "DMTLCF_ETAT_TRAITEMENT", "v2.DEMAT_MAJFO", "MAJFO_ID_DMTLCF", "MAJFO_ID_INSRC",
            "api/validation_requests", "RCS"),
        new("INPI_DCA", "comptes annuels", "v2.DEMAT_DCA", "DMTDCA_ID_DMTDCA", "DMTDCA_ID_DMND", "x.DMTDCA_ORIGINE = 'INPI_DCA'",
            "DMTDCA_IDREQUEST", "DMTDCA_NUMERO_NATIONAL_INPI", null, "DMTDCA_ETAT_TRAITEMENT", "v2.DEMAT_MAJFO_DCA", "MAJFO_ID_DMTDCA", "MAJFO_ID_DPTRC",
            "api/annual_account_validation_requests", "DCA"),
        new("INPI_DAS", "dépôt d'acte", "v2.DEMAT_DAS", "DMTDAS_ID_DMTDAS", "DMTDAS_ID_DMND", "x.DMTDAS_CODE_EMETTEUR = 'J0001'",
            "DMTDAS_IDREQUEST", "DMTDAS_NUMERO_NATIONAL_INPI", null, "DMTDAS_ETAT_TRAITEMENT", "v2.DEMAT_MAJFO", "MAJFO_ID_DMTDAS", "MAJFO_ID_DPTRC",
            "api/acte_deposit_validation_requests", "DAS")
    ];

    public bool EstFormalite => Edi == "INPI_FORMA";
    public string Fin => Edi + "_FIN";
    public string Reclam => Edi + "_RECLAM";
}

/// <summary>
/// NOS RÉPONSES DE FOND À L'INPI (lot 15 du plan-9ec7f16d, 24/12/2026) : la formalité, l'acte ou les comptes reçus du guichet unique sont VALIDÉS, REFUSÉS ou en
/// RÉCLAMATION. Six échanges de RIG v2 : INPI_FORMA, INPI_DAS et INPI_DCA, chacun en _FIN et _RECLAM (EdiFluxGenerique, *FinEdiSortant.cs, *ReclamEdiSortant.cs ; le JSON
/// vient d'Inpi.CreateValidationRequestInpiAndPJ et CreateRegularizationInpiAndPJ).
///
/// 1. PRÉPARER (extraire et construire de la V2) : la réponse devient un flux, ses lettres et un fichier de la base commune ; la ligne « S » de DEMAT_MAJFO la date dans le
///    greffe, et un dépôt validé ou refusé est clos (état 10). Une réponse dont la lettre n'est pas finie attend, sans erreur.
/// 2. ENVOYER : PUT de la validation ou du refus, POST de la réclamation. Second interrupteur, fermé lui aussi : <see cref="CleEnvoyer"/>. L'intention est notée
///    (edi.Transport) AVANT l'appel ; un appel sans réponse n'est pas rejoué avant d'avoir demandé à l'INPI où en est le dépôt.
///
/// Coupure entre les deux bases : le flux est validé d'abord. Au passage suivant, il est repris (aucune ligne du greffe ne le cite), jamais refait.
/// </summary>
public sealed partial class InpiReponses(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string NomTraitement = "echanges-inpi-reponses", ChargePreparer = "preparer", ChargeEnvoyer = "envoyer",
        CleGreffes = "Echanges:InpiReponses:Greffes", CleDelai = "Echanges:InpiReponses:DelaiHeures", CleEnvoyer = "Echanges:InpiReponses:Envoyer",
        CleReclamations = "Echanges:InpiReponses:CheminReclamations";

    // InpiForma.eFormaliteInpiStatus. RECLAMATION n'existe pas chez l'INPI, qui passe le dépôt en AMENDMENT_PENDING.
    internal const string Validee = "VALIDATED_PARTNER", Refusee = "REJECTED", EnReclamation = "RECLAMATION", AttendCorrection = "AMENDMENT_PENDING";
    private const string DefautPaiement = "9PAYINPI", Paiement = "PAYMENT_ISSUE", Clos = "10", DejaTraitee = "a déjà été rejetée ou validée";

    private readonly InpiApi? api = string.Equals(configuration[CleEnvoyer], "oui", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(configuration[CleGreffes])
        ? RecuperationInpi.Connexion(configuration, null) : null;
    private readonly int delai = string.IsNullOrWhiteSpace(configuration[CleDelai]) ? 1 : int.TryParse(configuration[CleDelai], NumberStyles.None, CultureInfo.InvariantCulture, out var h) && h > 0 ? h
        : throw new InvalidOperationException($"{CleDelai} : un nombre entier d'heures, au moins 1, est attendu.");

    public override string Nom => NomTraitement;

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var dues = new List<string>();
        await using (var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct))
            if ((await APreparerAsync(baseGreffe, delai, Maintenant(), ct)).Count > 0) dues.Add(ChargePreparer);
        if (api is not null && (await AEnvoyerAsync(cn, greffe.Code, ct)).Count > 0) dues.Add(ChargeEnvoyer);
        return dues;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge == ChargeEnvoyer) return api is null ? [] : await EnvoyerAsync(cn, api, greffe, Configuration[CleReclamations] ?? "/api/regularization_requests", Maintenant, ct);
        if (charge != ChargePreparer) throw ChargeInconnue(charge);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        return await PreparerAsync(baseGreffe, cn, greffe, delai, Maintenant, ct);
    }

    // ------------------------------------------------------------------------------------------------ CE QUI EST À RÉPONDRE

    internal sealed record Due(GenreReponse Genre, int Demande, char Etat, int Depot, string? Requete, string? National, string? Liasse, int? Objet, int? Evenement, int? Suite)
    {
        public string CodeEdi => Etat == 'N' ? Genre.Reclam : Genre.Fin;
        public string Statut => Etat switch { 'V' => Validee, 'O' => Refusee, _ => EnReclamation };
    }

    /// <summary>
    /// Les demandes à répondre (EDISOR_SQL_DATARIG_EXTRAIRE des six échanges, lu le 24/12/2026) : validées, refusées ou en réclamation, inchangées depuis le délai, et dont
    /// l'inscription, le dépôt ou la suite de réclamation n'a pas encore sa ligne « sortante ». Le « 10 » d'une formalité la sort aussi. Une réclamation de formalité vise la
    /// PREMIÈRE suite sans réponse (InpiFormaReclamEdiSortant.GetIdEvenementAttenduDetailToFlag), les autres la dernière.
    /// </summary>
    internal static async Task<IReadOnlyList<Due>> APreparerAsync(SqlConnection greffe, int delaiHeures, DateTime maintenant, CancellationToken ct)
    {
        var dues = new List<Due>();
        foreach (var g in GenreReponse.Tous)
        {
            await using var cmd = new SqlCommand($"""
                SELECT d.Id, d.Etat, x.{g.Id}, RTRIM(x.{g.Requete}), RTRIM(x.{g.National}), {(g.Liasse is null ? "NULL" : $"RTRIM(x.{g.Liasse})")},
                    {(g.EstFormalite ? "a.IdInscriptionRegistre" : "a.IdDepot")}, e.Id, s.Id
                FROM rcs.DemandeLiee d JOIN {g.Table} x ON x.{g.Demande} = d.Id
                LEFT JOIN rcs.Action a ON a.Id = d.IdAction AND a.CodeProcessus = d.CodeFonction
                OUTER APPLY (SELECT TOP (1) v.Id FROM rcs.Reclamation v WHERE v.IdDemande = d.Id AND v.TypeReclamation <> 'RETOURNER' ORDER BY v.Id) e
                OUTER APPLY (SELECT TOP (1) t.Id FROM rcs.ReclamationSuite t WHERE t.IdReclamation = e.Id
                    {(g.EstFormalite ? $"AND (d.Etat <> 'N' OR NOT EXISTS (SELECT 1 FROM {g.Suivi} q WHERE q.MAJFO_ID_EVATDT = t.Id))" : "")}
                    ORDER BY {(g.EstFormalite ? "CASE WHEN d.Etat = 'N' THEN t.TraiteeLe END, " : "")}t.Id DESC) s
                WHERE d.Etat IN ('V', 'O', 'N') AND d.ModifieeLe < DATEADD(hour, -@delai, @maintenant) AND {g.Filtre}
                  AND (d.Etat = 'V' OR s.Id IS NOT NULL {(g.EstFormalite ? "OR d.Etat = 'O'" : "")})
                  AND NOT EXISTS (SELECT 1 FROM {g.Suivi} m WHERE m.{g.Lien} = x.{g.Id} AND (d.Etat = 'V' AND (m.{g.Objet} = {(g.EstFormalite ? "a.IdInscriptionRegistre" : "a.IdDepot")}
                        {(g.Edi == "INPI_DAS" ? "OR x.DMTDAS_NUMERO_NATIONAL_INPI LIKE 'B%' AND m.MAJFO_EMETTEUR = 'INPI_DAS_FIN'" : "")})
                      OR d.Etat <> 'V' AND m.MAJFO_ID_EVATDT = s.Id))
                ORDER BY d.Id
                """, greffe) { CommandTimeout = 120 };
            cmd.Parameters.AddWithValue("@delai", delaiHeures);
            cmd.Parameters.AddWithValue("@maintenant", maintenant);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            string? S(int i) => r.IsDBNull(i) ? null : Convert.ToString(r[i], CultureInfo.InvariantCulture)?.Trim();
            int? N(int i) => r.IsDBNull(i) ? null : r.GetInt32(i);
            while (await r.ReadAsync(ct)) dues.Add(new(g, r.GetInt32(0), S(1)![0], r.GetInt32(2), S(3), S(4), S(5), N(6), N(7), N(8)));
        }
        return dues;
    }

    // ------------------------------------------------------------------------------------------------ PRÉPARER

    /// <summary>Un document joint : une édition de la V3 (son numéro de GED), ou une ligne d'édition que RIG v2 a rangée hors de la base.</summary>
    internal sealed record Lettre(string Nom, string? NumeroGed);

    internal static async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection greffe, SqlConnection commune, string codeGreffe, int delaiHeures, Func<DateTime> maintenant, CancellationToken ct,
        Func<Lettre, Task<byte[]?>>? pdf = null)
    {
        var erreurs = new List<string>();
        foreach (var due in await APreparerAsync(greffe, delaiHeures, maintenant(), ct))
            try { await UneAsync(greffe, commune, codeGreffe, due, maintenant(), pdf, ct); }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or SqlException)
            {
                erreurs.Add($"{due.CodeEdi}, demande {due.Demande} ({due.Genre.Nom}) : {(e is SqlException sql ? $"SQL {sql.Number}" : e.Message)}");
            }
        return erreurs;
    }

    private static async Task UneAsync(SqlConnection greffe, SqlConnection commune, string codeGreffe, Due due, DateTime le, Func<Lettre, Task<byte[]?>>? pdf, CancellationToken ct)
    {
        await using var txGreffe = (SqlTransaction)await greffe.BeginTransactionAsync(ct);
        var g = new GesteEnCours(greffe, txGreffe, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
            new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), le, null!);
        if (await LettresAsync(g, due, ct) is not { } lettres) return;   // une édition n'est pas finie : au prochain passage
        if (!int.TryParse(due.Requete, NumberStyles.None, CultureInfo.InvariantCulture, out var requete)) throw new InvalidDataException("le numéro de la demande chez l'INPI est vide.");
        if (due.Etat == 'V' && due.Objet is null && !Occultation(due))
            throw new InvalidDataException(due.Genre.EstFormalite ? "la formalité validée n'a pas d'inscription." : "le dépôt validé n'a pas de numéro de dépôt.");

        var (nom, numero) = await DemandeAsync(g, due.Demande, ct);
        var reference = new ParametresV2().Fixer("IdRequest", due.Requete);
        if (due.Genre.EstFormalite) reference.Fixer("NumFormalite", due.Liasse);
        reference.Fixer("NumNatInpi", due.National).Fixer("NumDemande", numero).Fixer("IdDemande", due.Demande.ToString(CultureInfo.InvariantCulture)).Fixer("EtatDemande", due.Etat.ToString()).Fixer("NomDemande", nom);
        var texteReference = FluxEntrants.Couper(reference.ToString(), FluxEntrants.LongueurReference)!;
        if (await OrphelinAsync(g, commune, codeGreffe, due, texteReference, ct) is { } orphelin)
        {
            await SuivreAsync(g, commune, null, due, orphelin, ct);
            await txGreffe.CommitAsync(ct);
            return;
        }

        var corps = await CorpsAsync(g, due, lettres, ct);
        var contenus = new List<(Lettre Lettre, byte[] Pdf)>();
        if (corps is not InpiReponseModele.Validation)
            foreach (var l in lettres)
                contenus.Add((l, await (pdf is null ? DonneesEdition.FichierGedAsync(greffe, txGreffe, l.NumeroGed, ct) : pdf(l)) is { } octets && FichierGed.Type(octets) == "application/pdf" ? octets
                    : throw new InvalidDataException(l.NumeroGed is null ? $"« {l.Nom} » est un fichier de RIG v2, absent de la base : cette réponse se finit dans RIG v2." : $"« {l.Nom} » n'est pas encore produit en PDF.")));

        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        int flux;
        await using (var cmd = new SqlCommand("""
            INSERT INTO edi.FluxSortant (CodeEdi, CodeGreffe, Etat, Flux, Type, Reference, CreeLe) VALUES (@e, @g, @etat, @x, 'TXT', @r, @le); SELECT CONVERT(int, SCOPE_IDENTITY());
            """, commune, tx))
        {
            cmd.Parameters.AddWithValue("@e", due.CodeEdi);
            cmd.Parameters.AddWithValue("@g", codeGreffe);
            cmd.Parameters.AddWithValue("@etat", EtatsFluxSortant.Extrait);
            cmd.Parameters.AddWithValue("@x", Octets(Formater(Json(corps))));
            cmd.Parameters.AddWithValue("@r", texteReference);
            cmd.Parameters.AddWithValue("@le", le);
            flux = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        }
        foreach (var (l, octets) in contenus)
        {
            await using var ajout = new SqlCommand("INSERT INTO edi.PieceJointeSortant (IdFlux, Nom, Type, Contenu, CreeLe) VALUES (@f, @n, 'PDF', @c, @le)", commune, tx);
            ajout.Parameters.AddWithValue("@f", flux);
            ajout.Parameters.AddWithValue("@n", l.Nom);
            ajout.Parameters.AddWithValue("@c", octets);
            ajout.Parameters.AddWithValue("@le", le);
            await ajout.ExecuteNonQueryAsync(ct);
        }
        // ConstruireFichier : le même JSON, les documents dedans. Une validation part telle que le flux ; les autres sans mise en page.
        var fichier = Octets(corps is InpiReponseModele.Validation ? Formater(Json(corps)) : Json(AvecDocuments(corps, contenus)));
        var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, due.CodeEdi, "TXT", due.Statut, le, ct);
        var nomFichier = $"{codeGreffe}_{(due.Etat == 'N' ? "" : "VALIDATION_REQUEST_")}{due.Statut}_{requete}";
        await FluxSortants.FinirFichierAsync(commune, tx, idFichier, nomFichier, fichier, null, [flux], le, ct);
        await SuivreAsync(g, commune, tx, due, flux, ct);
        await tx.CommitAsync(ct);
        await txGreffe.CommitAsync(ct);
    }

    private static bool Occultation(Due due) => due.Genre.Edi == "INPI_DAS" && due.National?.StartsWith('B') == true;

    /// <summary>Un flux de cette demande que la base commune a gardé et que le greffe ne connaît pas : le serveur s'est arrêté entre les deux validations.</summary>
    private static async Task<int?> OrphelinAsync(GesteEnCours g, SqlConnection commune, string codeGreffe, Due due, string reference, CancellationToken ct)
    {
        var candidats = new List<int>();
        await using (var cmd = new SqlCommand("SELECT Id FROM edi.FluxSortant WHERE CodeEdi = @e AND CodeGreffe = @g AND Etat = @dans AND Reference = @r ORDER BY Id DESC", commune))
        {
            cmd.Parameters.AddWithValue("@e", due.CodeEdi);
            cmd.Parameters.AddWithValue("@g", codeGreffe);
            cmd.Parameters.AddWithValue("@dans", EtatsFluxSortant.DansFichier);
            cmd.Parameters.AddWithValue("@r", reference);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) candidats.Add(r.GetInt32(0));
        }
        foreach (var id in candidats)
        {
            await using var r = await g.LireAsync($"SELECT 1 FROM {due.Genre.Suivi} WHERE MAJFO_ID_FLUSOR = @f AND {due.Genre.Lien} = @x", ct, new SqlParameter("@f", id), new SqlParameter("@x", due.Depot));
            if (!await r.ReadAsync(ct)) return id;
        }
        return null;
    }

    /// <summary>_CreateDematMajfo, _CreerDematMajfoDas, _CreerDematMajfoDca : la ligne « sortante » du greffe, puis le dépôt clos s'il est validé ou refusé.</summary>
    private static async Task SuivreAsync(GesteEnCours g, SqlConnection commune, SqlTransaction? tx, Due due, int flux, CancellationToken ct)
    {
        int ordre;
        await using (var r = await g.LireAsync($"SELECT ISNULL(MAX(MAJFO_NUM_ORDRE), 0) + 1 FROM {due.Genre.Suivi} WITH (UPDLOCK, HOLDLOCK) WHERE {due.Genre.Lien} = @x AND MAJFO_SENS = 'S'", ct, new SqlParameter("@x", due.Depot)))
        {
            await r.ReadAsync(ct);
            ordre = Convert.ToInt32(r[0], CultureInfo.InvariantCulture);
        }
        var valeurs = new Dictionary<string, object?>
        {
            [due.Genre.Lien] = due.Depot, ["MAJFO_SENS"] = "S", ["MAJFO_DATE_CREATION"] = g.Maintenant, ["MAJFO_NUM_ORDRE"] = (short)ordre, ["MAJFO_INDICE_TRANS"] = ordre.ToString(CultureInfo.InvariantCulture),
            ["MAJFO_ID_DMND"] = due.Demande, ["MAJFO_ID_FLUSOR"] = flux
        };
        if (due.Etat != 'V') valeurs["MAJFO_ID_EVATDT"] = due.Suite;
        else if (Occultation(due)) valeurs["MAJFO_EMETTEUR"] = due.CodeEdi;
        else valeurs[due.Genre.Objet] = due.Objet;
        if (due.Genre.Suivi == "v2.DEMAT_MAJFO") valeurs["MAJFO_CLOTUREE"] = due.Genre.EstFormalite && due.Etat != 'N';
        var id = await g.InsererAsync(due.Genre.Suivi, "MAJFO_ID_MAJFO", valeurs, ct);
        if (due.Etat != 'N')
            await g.EcrireAsync($"UPDATE {due.Genre.Table} SET {due.Genre.Etat} = '{Clos}' WHERE {due.Genre.Id} = @x", ct, new SqlParameter("@x", due.Depot));
        await using var lier = new SqlCommand("UPDATE edi.FluxSortant SET RigId = @r WHERE Id = @f", commune, tx);
        lier.Parameters.AddWithValue("@r", id);
        lier.Parameters.AddWithValue("@f", flux);
        await lier.ExecuteNonQueryAsync(ct);
    }

    // ------------------------------------------------------------------------------------------------ LE CONTENU

    private sealed record MotifSaisi(string Code, string? Texte, bool Survenu, int Ordre, decimal Manquant, int? Inpi, string? CodeInpi, bool Reclamable, bool Refusable);

    /// <summary>Le JSON de RIG v2, sans les documents : Inpi.CreateValidationRequestInpiAndPJ et CreateRegularizationInpiAndPJ.</summary>
    internal static async Task<object> CorpsAsync(GesteEnCours g, Due due, IReadOnlyList<Lettre> lettres, CancellationToken ct)
    {
        var facture = await FactureAsync(g, due.Demande, ct);
        if (due.Etat == 'V')
        {
            if (due.Genre.Edi == "INPI_DCA" && facture is null or 0m) throw new InvalidDataException(facture is null ? "aucune facture n'est rattachée aux comptes annuels." : "la facture des comptes annuels est à zéro.");
            return new InpiReponseModele.Validation { totalAmountExpected = Centimes(facture ?? 0m) };
        }

        var (fraisReclamation, fraisRefus, motifs, montantAffaire) = await EvenementAsync(g, due, ct);
        var joints = lettres.Where(l => !l.Nom.Contains("facture", StringComparison.CurrentCultureIgnoreCase)).Select(l => new InpiReponseModele.PieceJointe { nomDocument = l.Nom }).ToList();
        if (due.Etat == 'O')
        {
            var refus = new InpiReponseModele.Refus { piecesJointes = joints };
            if (due.Evenement is null) return refus;   // un refus direct sans étape de réclamation
            if (fraisRefus > 0) refus.totalAmountExpected = refus.rejectionFeeAmount = Centimes(fraisRefus);
            if (facture is { } montant) refus.totalAmountExpected = Centimes(montant);
            refus.rejectionReasons.AddRange(motifs.Where(m => !m.Survenu).Select(m => Raison(m, true, due.Genre) ?? throw Interdit(m, true)));
            // FDDA 17964 : tous les motifs sont levés, on dit le dernier.
            if (refus.rejectionReasons.Count == 0)
                refus.rejectionReasons.Add(motifs.Where(m => m.Survenu).OrderByDescending(m => m.Ordre).FirstOrDefault() is { } dernier && Raison(dernier, true, due.Genre) is { } defaut
                    ? defaut : throw new InvalidDataException("aucun motif de refus n'a pu être déterminé."));
            return refus;
        }

        if (await RefusDejaDitAsync(g, due, ct)) throw new InvalidDataException("la demande est en réclamation mais ses suites portent un refus : vérifier son état.");
        var reclamation = new InpiReponseModele.Reclamation { piecesJointes = joints };
        var ouverts = motifs.Where(m => !m.Survenu).ToList();
        if (fraisReclamation > 0 && !ouverts.Any(m => m.Code == DefautPaiement))
            reclamation.regularizationObjects.Add(new() { type = Paiement, regularizationFeeAmount = Centimes(fraisReclamation), observation = "Frais de réclamation" });
        var premier = true;
        foreach (var m in ouverts)
            if (m.Code == DefautPaiement)
            {
                // Les frais ne se demandent qu'une fois (Bug 16787), le total est celui de l'affaire plus ce qui manque.
                reclamation.regularizationObjects.Add(new()
                {
                    type = Paiement, regularizationFeeAmount = premier && fraisReclamation > 0 ? Centimes(fraisReclamation) : 0, observation = "Défaut de paiement de la formalité",
                    totalAmountExpected = Centimes((montantAffaire ?? throw new InvalidDataException("la demande n'a pas d'affaire.")) + m.Manquant)
                });
                premier = false;
            }
            else reclamation.regularizationObjects.Add(new() { type = Raison(m, false, due.Genre) ?? throw Interdit(m, false), observation = m.Texte ?? "" });
        if (reclamation.regularizationObjects.Count == 0)
            reclamation.regularizationObjects.Add(motifs.Where(m => m.Survenu).OrderByDescending(m => m.Ordre).FirstOrDefault() is { } dernier
                ? new() { type = Raison(dernier, false, due.Genre), observation = dernier.Texte ?? "" } : throw new InvalidDataException("aucun motif de réclamation n'a pu être déterminé."));
        var visee = $"{due.Genre.Racine}/{due.Requete}";
        switch (due.Genre.Edi)
        {
            case "INPI_FORMA": reclamation.validationRequest = "/" + visee; break;   // la seule avec la barre devant, comme dans RIG v2
            case "INPI_DCA": reclamation.annualAccountValidationRequest = visee; break;
            default: reclamation.acteDepositValidationRequest = visee; break;
        }
        return reclamation;
    }

    private static InvalidDataException Interdit(MotifSaisi m, bool refus) => new($"le motif « {m.CodeInpi} » ({m.Code}) n'est pas un motif de {(refus ? "refus" : "réclamation")} pour l'INPI.");

    // Inpi._GetMotifRejet : sans correspondance, « autre » ; un motif hors de la liste de l'INPI, ou fermé à ce geste, ne part pas.
    private static readonly HashSet<string> Raisons = ["INADEQUATE_TERRITORY", "INCOMPETENCE", "IMMAT_INAPPROPRIATE", "ATTACHMENT_ERROR", "CONSTITUTION_CONFORMITY", "EXERCISE_INCOMPATIBILITY", "PERIOD_OVERDUE",
        Paiement, "MISSING_ATTACHMENTS", "MISSING_ACTS", "TECHNICAL_ERROR", "OTHER", "NON_REGISTRATION_RCS"];

    private static string? Raison(MotifSaisi m, bool refus, GenreReponse genre) => m.CodeInpi is null ? "OTHER" : Raisons.Contains(m.CodeInpi) && (refus ? m.Refusable : m.Reclamable) ? m.CodeInpi : null;

    /// <summary>Inpi.FormatMontantToCentimes : (montant * 100).ToString("0.#").ToInt32().</summary>
    private static int Centimes(decimal montant) => (int)Math.Round(montant * 100, 0, MidpointRounding.AwayFromZero);

    private static async Task<(string Nom, string Numero)> DemandeAsync(GesteEnCours g, int demande, CancellationToken ct)
    {
        await using var r = await g.LireAsync("SELECT ISNULL(Nom, ''), RTRIM(NumeroDemande) FROM rcs.Demande WHERE Id = @d", ct, new SqlParameter("@d", demande));
        return await r.ReadAsync(ct) ? (r.GetString(0).TrimEnd(), r.GetString(1)) : throw new InvalidDataException("la demande a disparu.");
    }

    // Demande.GetFactureByAffaire(eWhichFacture.Last) : la dernière facture de l'affaire, d'où qu'elle vienne.
    private static async Task<decimal?> FactureAsync(GesteEnCours g, int demande, CancellationToken ct)
    {
        await using var r = await g.LireAsync("""
            SELECT TOP (1) f.MontantTtc AS FACTU_MONTANT_TTC FROM rcs.Demande d JOIN rcs.Demande t ON t.IdAffaire = d.IdAffaire JOIN fac.Facture f ON f.NumeroDemande = t.NumeroDemande
            WHERE d.Id = @d ORDER BY f.DateFacture DESC, f.NumeroFacture DESC
            """, ct, new SqlParameter("@d", demande));
        return await r.ReadAsync(ct) ? r.IsDBNull(0) ? 0m : Convert.ToDecimal(r[0], CultureInfo.InvariantCulture) : null;
    }

    private static async Task<bool> RefusDejaDitAsync(GesteEnCours g, Due due, CancellationToken ct)
    {
        if (!due.Genre.EstFormalite) return false;
        await using var r = await g.LireAsync("SELECT TOP (1) 1 FROM rcs.ReclamationSuite WHERE IdReclamation = @e AND EtatDemande = 'O'", ct, new SqlParameter("@e", due.Evenement!.Value));
        return await r.ReadAsync(ct);
    }

    /// <summary>
    /// Ce que le guichet unique admet d'un de ses 13 motifs (RIG v2 : CODE_MOTIF_INPI, CMI_RCS/DAS/DCA_RECL et _REF, releve sur RIG_DEV le 01/01/2027), selon la demande : au registre (RCS), un depot d'actes (DAS),
    /// un depot de comptes (DCA). Un refus s'ecrit toujours ; seules les reclamations au registre et les depots en ecartent.
    /// </summary>
    private static bool Admis(string droit, int? motif, bool refus) => motif switch
    {
        1 or 4 or 8 or 9 or 11 or 12 => true,
        2 or 3 or 5 or 6 => droit == "RCS",
        7 or 13 => refus,
        10 => droit is "RCS" or "DAS",
        _ => false,
    };

    private static async Task<(decimal FraisReclamation, decimal FraisRefus, List<MotifSaisi> Motifs, decimal? Affaire)> EvenementAsync(GesteEnCours g, Due due, CancellationToken ct)
    {
        var (reclamation, refus, affaire) = (0m, 0m, (decimal?)null);
        static decimal D(object v) => v is DBNull ? 0m : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
        await using (var r = await g.LireAsync("""
            SELECT e.FraisReclamation, e.FraisRefus, a.Id, a.MontantInpi FROM rcs.Demande d LEFT JOIN rcs.Reclamation e ON e.Id = @e
            LEFT JOIN rcs.Affaire a ON a.Id = d.IdAffaire WHERE d.Id = @d
            """, ct, new SqlParameter("@e", (object?)due.Evenement ?? DBNull.Value), new SqlParameter("@d", due.Demande)))
            if (await r.ReadAsync(ct)) (reclamation, refus, affaire) = (D(r[0]), D(r[1]), r.IsDBNull(2) ? null : D(r[3]));
        var motifs = new List<MotifSaisi>();
        await using (var r = await g.LireAsync($"""
            SELECT RTRIM(m.Motif), m.Texte, m.EstLeve, m.Ordre, m.MontantManquant, c.MotifInpi, RTRIM(i.CodePartenaire)
            FROM rcs.ReclamationMotif m LEFT JOIN ref.Motif c ON c.Code = m.Motif LEFT JOIN edi.EquivalenceCode i ON i.Partenaire = N'Inpi' AND i.Liste = N'MotifInpi' AND i.CodeGreffe = CONVERT(nvarchar(20), c.MotifInpi)
            WHERE m.IdReclamation = @e ORDER BY m.Id
            """, ct, new SqlParameter("@e", (object?)due.Evenement ?? DBNull.Value)))
            while (await r.ReadAsync(ct))
            {
                // Un motif que l'INPI ne connait pas n'a pas de numero chez elle.
                var inpi = r.IsDBNull(6) ? (int?)null : r.GetInt32(5);
                motifs.Add(new(r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), Convert.ToBoolean(r[2]), Convert.ToInt32(r[3]), D(r[4]), inpi, r.IsDBNull(6) ? null : r.GetString(6),
                    Admis(due.Genre.Droit, inpi, refus: false), Admis(due.Genre.Droit, inpi, refus: true)));
            }
        return (reclamation, refus, motifs, affaire);
    }

    /// <summary>
    /// Les documents de la réponse (EdiInpiFormalite.GetDemandesEditionAExtraire et GetLignesEditionAExtraire) : la lettre et, pour un refus, la facture. Null : une édition
    /// n'est pas finie, on attend. Le code d'une maquette se compare sans « LOT1_ » ni « _DEMAT », que la V3 ajoute.
    /// </summary>
    internal static async Task<IReadOnlyList<Lettre>?> LettresAsync(GesteEnCours g, Due due, CancellationToken ct)
    {
        string[] codes = due.Etat switch
        {
            'N' => ["LOT2_RECLAM_RCS", "ARECLAREJ_7_IMP"],
            'O' => ["LOT2_ARECLARET_20", "LOT2_ARECLARET_22", "LOT2_ARECLARET_23", "LOT2_ARECLARET_24", "LOT2_ARECLARET_32", "LOT2_ARECLARET_33", "LOT2_ARECLARET_34", "FACT_3_IMP", "REFUS_DCA_DEMAT_STD", "REFUS_DCA_DEMAT_DIR"],
            _ => []
        };
        var editions = new List<(string Code, string Phase, string Libelle, string? Ged)>();
        await using (var r = await g.LireAsync("SELECT ISNULL(DMNED_CODE_MAQUETTE, ''), ISNULL(DMNED_PHASE_TRAITEMENT, ''), ISNULL(DMNED_LIBELLE_DOCUMENT, ''), DMNED_NUM_DOCUMENT_EDITION FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d ORDER BY DMNED_ID_DMNED",
            ct, new SqlParameter("@d", due.Demande)))
            while (await r.ReadAsync(ct))
            {
                var code = r.GetString(0).Trim();
                if (code.StartsWith("LOT1_", StringComparison.Ordinal)) code = code[5..];
                if (code.EndsWith("_DEMAT", StringComparison.Ordinal)) code = code[..^6];
                editions.Add((code, r.GetString(1).Trim(), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3)));
            }
        if (editions.Any(e => e.Phase is not ("P" or "E"))) return null;
        static string Nom(string libelle) => InpiConversion.Redresser(libelle.TrimEnd().Replace(".pdf", "") + ".pdf");
        var lettres = codes.Select(c => editions.LastOrDefault(e => e.Code == c)).Where(e => e.Code is not null).Select(e => new Lettre(Nom(e.Libelle), e.Ged ?? "")).ToList();
        if (due.Etat == 'V') return lettres;
        // Les lignes d'édition de la première génération, que seul RIG v2 écrit : une réclamation ne joint que celles du dernier envoi au client.
        await using var l = await g.LireAsync($"""
            SELECT RTRIM(l.LGEDT_CODE_MODELE_DOC), COALESCE(NULLIF(RTRIM(c.R_CODEMODELE_DEVELOPPE_EDIT), ''), RTRIM(c.R_CODEMODELE_LIBELLE_ECRAN), '') FROM v2.LIGNE_EDITION l LEFT JOIN v2.CODE_MODELE_DOC c ON c.R_CODEMODELE_VALEUR = l.LGEDT_CODE_MODELE_DOC
            WHERE l.LGEDT_ID_DMND = @d AND {(due.Etat == 'O' ? "(l.LGEDT_CODE_MODELE_DOC LIKE 'ARECLARET%' OR l.LGEDT_CODE_MODELE_DOC LIKE 'FACT[_]%')"
                : "l.LGEDT_CODE_MODELE_DOC LIKE 'ARECLAREJ%' AND l.LGEDT_ID_INFDS = (SELECT MAX(i.INFDS_ID_INFDS) FROM v2.LIGNE_EDITION k JOIN v2.INFO_DESTINATAIRE i ON i.INFDS_ID_INFDS = k.LGEDT_ID_INFDS WHERE k.LGEDT_ID_DMND = @d AND i.INFDS_CLIENT = 1)")}
            ORDER BY l.LGEDT_DESTINATION_PHYSIQUE, l.LGEDT_NUM_ORDRE, l.LGEDT_ID_LGEDT
            """, ct, new SqlParameter("@d", due.Demande));
        while (await l.ReadAsync(ct))
            if (editions.All(e => e.Code != l.GetString(0))) lettres.Add(new(Nom(l.GetString(1)), null));   // la facture refaite par la V3 remplace celle de RIG v2
        return lettres;
    }

    private static object AvecDocuments(object corps, IReadOnlyList<(Lettre Lettre, byte[] Pdf)> contenus)
    {
        var pieces = corps is InpiReponseModele.Refus x ? x.piecesJointes : ((InpiReponseModele.Reclamation)corps).piecesJointes;
        var documents = contenus.Where(c => !c.Lettre.Nom.Contains("facture", StringComparison.CurrentCultureIgnoreCase)).ToList();
        foreach (var (piece, document) in pieces.Zip(documents)) piece.documentBase64 = Convert.ToBase64String(document.Pdf);
        if (corps is InpiReponseModele.Refus refus && contenus.FirstOrDefault(c => c.Lettre.Nom.Equals("facture.pdf", StringComparison.OrdinalIgnoreCase)) is { Pdf: { } facture })
            refus.montantsObligatoiresBase64 = Convert.ToBase64String(facture);
        return corps;
    }

    internal static string Json(object corps)
    {
        using var flux = new MemoryStream();
        new DataContractJsonSerializer(corps.GetType()).WriteObject(flux, corps);
        // Le .NET Framework de RIG v2 écrit « \u000d\u000a » là où .NET 10 écrit « \r\n » : même texte pour l'INPI, mais on garde ses octets.
        return Echappement().Replace(Encoding.UTF8.GetString(flux.ToArray()), m => m.Value[1] switch { 'r' => "\\u000d", 'n' => "\\u000a", 't' => "\\u0009", 'b' => "\\u0008", 'f' => "\\u000c", _ => m.Value });
    }

    [GeneratedRegex(@"\\.")]
    private static partial Regex Echappement();

    // File.WriteAllText(…, Encoding.UTF8) : la marque d'ordre en tête.
    private static byte[] Octets(string json) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(json)];

    /// <summary>AmiJson.FormatJson, sa mise en page exacte (4 blancs, « : » suivi d'un blanc, lignes vides retirées, \n seul).</summary>
    internal static string Formater(string json)
    {
        var (s, retrait, cite) = (new StringBuilder(), 0, false);
        void Ligne() => s.Append('\n').Append(' ', 4 * retrait);
        for (var i = 0; i < json.Length; i++)
        {
            var c = json[i];
            if (c == '"')
            {
                var barres = 0;
                for (var j = i; j > 0 && json[--j] == '\\';) barres++;
                if (barres % 2 == 0) cite = !cite;
            }
            if (cite || c is not ('{' or '[' or '}' or ']' or ',' or ':')) { s.Append(c); continue; }
            if (c is '}' or ']') { retrait--; Ligne(); }
            s.Append(c);
            if (c is '{' or '[') { retrait++; Ligne(); }
            else if (c == ',') Ligne();
            else if (c == ':') s.Append(' ');
        }
        return string.Join("\n", s.ToString().Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)));
    }

    // ------------------------------------------------------------------------------------------------ ENVOYER

    internal sealed record AEnvoyer(int Fichier, string CodeEdi, string Statut, string Requete, bool Tente);

    private static readonly string[] CodesEdi = [.. GenreReponse.Tous.SelectMany(g => new[] { g.Fin, g.Reclam })];

    internal static async Task<IReadOnlyList<AEnvoyer>> AEnvoyerAsync(SqlConnection commune, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT f.Id, f.CodeEdi, f.IdfCft, f.Nom, CASE WHEN t.IdFichier IS NULL THEN 0 ELSE 1 END FROM edi.FichierSortant f LEFT JOIN edi.Transport t ON t.IdFichier = f.Id
            WHERE f.CodeEdi IN ({string.Join(", ", CodesEdi.Select(c => $"'{c}'"))}) AND f.Etat = @construit AND EXISTS (SELECT 1 FROM edi.FluxSortant x WHERE x.IdFichier = f.Id AND x.CodeGreffe = @g) ORDER BY f.Id
            """, commune);
        cmd.Parameters.AddWithValue("@construit", EtatsFichierSortant.Construit);
        cmd.Parameters.AddWithValue("@g", greffe);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lus = new List<AEnvoyer>();
        while (await r.ReadAsync(ct)) lus.Add(new(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3)[(r.GetString(3).LastIndexOf('_') + 1)..], r.GetInt32(4) == 1));
        return lus;
    }

    /// <summary>
    /// Un envoi par fichier. Refusé par l'INPI (4xx) : le fichier passe en erreur, avec sa raison, et ne repart pas seul. « Déjà rejetée ou validée » vaut un envoi fait
    /// (Inpi.IsErrorToIgnore). Sans réponse : le passage suivant lit l'état du dépôt chez l'INPI, et ne renvoie que s'il n'a pas bougé.
    /// </summary>
    internal static async Task<IReadOnlyList<string>> EnvoyerAsync(SqlConnection commune, InpiApi api, string greffe, string cheminReclamations, Func<DateTime> maintenant, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var f in await AEnvoyerAsync(commune, greffe, ct))
        {
            var racine = "/" + GenreReponse.Tous.Single(g => f.CodeEdi.StartsWith(g.Edi, StringComparison.Ordinal)).Racine;
            var reclamation = f.Statut == EnReclamation;
            try
            {
                if (f.Tente && await api.StatutAsync($"{racine}/{f.Requete}", ct) == (reclamation ? AttendCorrection : f.Statut)) { await FinirAsync(commune, f.Fichier, null, maintenant(), ct); continue; }
                var contenu = await ReserverAsync(commune, f.Fichier, f.Tente, racine, maintenant(), ct);
                if (contenu is null) continue;   // un autre serveur s'en charge
                await api.RepondreAsync(reclamation ? HttpMethod.Post : HttpMethod.Put, reclamation ? cheminReclamations : $"{racine}/{f.Requete}", contenu, ct);
                await FinirAsync(commune, f.Fichier, null, maintenant(), ct);
            }
            catch (InpiInjoignable e) when (e.Code is >= System.Net.HttpStatusCode.BadRequest and < System.Net.HttpStatusCode.InternalServerError and not System.Net.HttpStatusCode.TooManyRequests
                and not System.Net.HttpStatusCode.Unauthorized and not System.Net.HttpStatusCode.RequestTimeout)
            {
                var deja = e.Reponse?.Contains(DejaTraitee, StringComparison.OrdinalIgnoreCase) == true;
                await FinirAsync(commune, f.Fichier, deja ? null : $"Refusé par l'INPI ({(int)e.Code}) : {e.Reponse}", maintenant(), ct);
                if (!deja) erreurs.Add($"{f.CodeEdi}, dépôt {f.Requete} : réponse refusée par l'INPI ({(int)e.Code}), motif sur le fichier {f.Fichier}.");
            }
            catch (InpiInjoignable e) { erreurs.Add($"{f.CodeEdi}, dépôt {f.Requete} : envoi en suspens, {e.Message}"); }
        }
        return erreurs;
    }

    /// <summary>Note l'intention d'envoyer AVANT l'appel, et rend le contenu ; null si un autre serveur s'en charge.</summary>
    internal static async Task<string?> ReserverAsync(SqlConnection commune, int fichier, bool tente, string racine, DateTime le, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT Contenu FROM edi.FichierSortant WHERE Id = @f AND Etat = @construit", commune);
        cmd.Parameters.AddWithValue("@f", fichier);
        cmd.Parameters.AddWithValue("@construit", EtatsFichierSortant.Construit);
        if (await cmd.ExecuteScalarAsync(ct) is not byte[] contenu) return null;
        await using var noter = new SqlCommand(tente ? "UPDATE edi.Transport SET Essai += 1, ReserveLe = @le WHERE IdFichier = @f AND DeposeLe IS NULL"
            : "INSERT INTO edi.Transport (IdFichier, Empreinte, Dossier, ReserveLe) SELECT @f, @h, @d, @le WHERE NOT EXISTS (SELECT 1 FROM edi.Transport WITH (UPDLOCK, HOLDLOCK) WHERE IdFichier = @f)", commune);
        noter.Parameters.AddWithValue("@f", fichier);
        noter.Parameters.AddWithValue("@h", SHA256.HashData(contenu));
        noter.Parameters.AddWithValue("@d", racine);
        noter.Parameters.AddWithValue("@le", le);
        return await noter.ExecuteNonQueryAsync(ct) == 1 ? Encoding.UTF8.GetString(contenu).TrimStart('\uFEFF') : null;
    }

    internal static async Task FinirAsync(SqlConnection commune, int fichier, string? erreur, DateTime le, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using var cmd = new SqlCommand("""
            UPDATE edi.Transport SET DeposeLe = ISNULL(DeposeLe, @le), RetourLe = @le, EstReussi = @ok WHERE IdFichier = @f;
            UPDATE edi.FichierSortant SET Etat = @etat, Erreur = @err WHERE Id = @f;
            """, commune, tx);
        cmd.Parameters.AddWithValue("@f", fichier);
        cmd.Parameters.AddWithValue("@le", le);
        cmd.Parameters.AddWithValue("@ok", erreur is null);
        cmd.Parameters.AddWithValue("@etat", erreur is null ? EtatsFichierSortant.EnvoiCftSucces : EtatsFichierSortant.EnvoiCftErreur);
        cmd.Parameters.AddWithValue("@err", (object?)erreur ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }
}

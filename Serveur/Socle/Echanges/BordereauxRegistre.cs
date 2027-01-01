using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES BORDEREAUX BODACC DU REGISTRE (lot 26 du plan-30d57fd7, 01/01/2027) : préparer, régénérer, transmettre, supprimer. L'écran « Envois au BODACC » (EcrivainEnvoisBodacc) et le passage du
/// soir (EnvoiAnnoncesBodacc) jouent les mêmes fonctions. Les procédures collectives gardent leur propre bordereau : <see cref="BodaccBordereau"/>.
///
/// SOURCE : RIG v2 2026.6.6, RIG\DLL\Processus\BODACC\BodaccRcsCommun.
///   - LA SÉLECTION (SelectionBodaccRcs.cs, ClauseWhere et Jointures) : une annonce « à envoyer » (1) depuis le 01/01/2008, ou « à envoyer après suspension » (8) sans borne basse, jusqu'à la date
///     choisie. Sa date : l'arrivée pour un avis préalable, la formalité au registre pour A et B, le dépôt pour C et CBC. Les B0005 font la ligne « B RCS urgents », à part des modifications.
///   - PRÉPARER (BordereauRcsService.CreerBordereau) : bordereau « 1 », annonces « préparées » (13), avis écrit et contrôlé par le schéma de la DILA. Rien ne part.
///   - RÉGÉNÉRER (CorrigerBordereau), SUPPRIMER (SupprimerBordereau ; les annonces reviennent à 8) : tant que le bordereau n'est pas transmis.
///   - TRANSMETTRE (FlaguerBordereaux, FlaguerAnnoncesTransmises) : bordereau « 2 », annonces « envoyées » (2). L'échange du soir les prend alors (AnnoncesBodacc.ExtraireAsync).
///   - LE SOIR (BodaccAutoService.cs) : selon les quatre réglages BODACC_AUTO_*, absents : rien ne part seul. L'annonce en erreur ou mal facturée est écartée seule.
/// Une annonce déjà portée par un bordereau, ou dont l'avis est déjà écrit, ne se reprend pas à l'état 1 : elle a pu partir par l'ancien échange.
/// </summary>
internal static class BordereauxRegistre
{
    /// <summary>Une ligne du choix de l'agent. <paramref name="Type"/> : le type de bordereau qu'elle alimente ; <paramref name="Reglage"/> : son envoi automatique.</summary>
    internal sealed record Ligne(string Code, string Libelle, string Type, string Reglage);

    internal const string AutoUrgents = "BODACC_AUTO_URGENTS", AutoNonUrgents = "BODACC_AUTO_NON_URGENTS", AutoDepots = "BODACC_AUTO_DCA", AutoCbc = "BODACC_AUTO_CBC";

    /// <summary>« B RCS urgents » : les transmissions universelles de patrimoine (B0005).</summary>
    internal const string BUrgent = "BU", TypeBUrgent = "B0005";

    internal static readonly IReadOnlyList<Ligne> Lignes =
    [
        new("AP", "Avis préalables", "AP", AutoUrgents), new("AU", "A RCS urgents", "AU", AutoUrgents), new(BUrgent, "B RCS urgents", "B", AutoUrgents),
        new("ANU", "A RCS non urgents", "ANU", AutoNonUrgents), new("B", "B RCS modifications", "B", AutoNonUrgents), new("BR", "B RCS radiations", "BR", AutoNonUrgents),
        new("C", "C dépôts de comptes annuels", "C", AutoDepots), new("CBC", "Rapports impôt sur les bénéfices (CBC)", "CBC", AutoCbc),
    ];

    private static readonly DateTime Debut = new(2008, 1, 1);

    /// <summary>Un type rangé sous son nom d'aujourd'hui (TypeBordereauRcs.ConditionBordereau : A, AUI et B_R sont d'anciens codes). Null : pas un bordereau du registre.</summary>
    internal static string? TypeActuel(string type) => type.Trim() switch
    {
        "A" => "ANU", "AUI" => "AU", "B_R" => "BR", "AP" or "ANU" or "AU" or "B" or "BR" or "C" or "CBC" => type.Trim(), _ => null,
    };

    internal static string Libelle(string type) => Lignes.FirstOrDefault(l => l.Code == TypeActuel(type))?.Libelle ?? type;

    /// <summary>Le bordereau <c>r</c> est du registre (pas une procédure collective).</summary>
    internal const string DuRegistre = "r.Support = N'Bodacc' AND r.TypeBordereau IN ('AP', 'A', 'ANU', 'AU', 'AUI', 'B', 'BR', 'B_R', 'C', 'CBC')";

    /// <summary>Le bordereau <c>r</c> n'est pas transmis. RIG v2 le lit dans BRDRC_TRANSBOD, la demande qui l'a transmis ; ces quatre colonnes disent la même chose (RIG_DEV, 01/01/2027 : les mêmes 10).</summary>
    internal const string NonTransmis = "r.TransmisLe IS NULL AND r.IdFluxSortant IS NULL AND ISNULL(r.EtatXml, '') NOT IN ('2', '3') AND ISNULL(r.Etat, '1') = '1'";

    /// <summary>Les annonces à mettre en bordereau, avec leur ligne et leur jour. <paramref name="verrou"/> : elles se réservent pour la transaction.</summary>
    internal static string AEnvoyer(bool verrou = false) => $"""
        SELECT b.Id, x.Ligne, x.Jour, b.Etat
        FROM edi.Annonce AS b {(verrou ? "WITH (UPDLOCK)" : "")}
        INNER JOIN edi.TypeAnnonce AS t ON t.Support = b.Support AND t.Code = b.TypeAnnonce
        INNER JOIN rcs.Action AS a ON a.IdAnnonceBodacc = b.Id
        LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre
        LEFT JOIN rcs.Depot AS p ON p.Id = a.IdDepot
        CROSS APPLY (SELECT CASE WHEN b.TypeAnnonce = '{AnnoncesBodacc.TypeCbc}' THEN 'CBC' WHEN t.TypeBordereau = 'B' AND b.TypeAnnonce = '{TypeBUrgent}' THEN '{BUrgent}'
                                 WHEN t.TypeBordereau = 'C' AND ISNULL(p.CategorieDepot, '') <> 'B' THEN NULL ELSE t.TypeBordereau END AS Ligne,
                            CASE WHEN t.TypeBordereau = 'C' OR b.TypeAnnonce = '{AnnoncesBodacc.TypeCbc}' THEN p.DateDepot WHEN t.TypeBordereau = 'AP' THEN CONVERT(date, a.DateArrivee)
                                 ELSE CONVERT(date, i.DateFormalite) END AS Jour) AS x
        WHERE b.Support = N'Bodacc' AND b.IdEvenement IS NULL AND b.NatureAnnonce IN ('C', 'M', 'S') AND b.NumeroBordereau IS NULL
          AND x.Ligne IN ('AP', 'AU', '{BUrgent}', 'ANU', 'B', 'BR', 'C', 'CBC') AND EXISTS (SELECT 1 FROM edi.AnnonceContenu AS k WHERE k.IdAnnonce = b.Id)
          AND (b.Etat = '8' OR b.Etat = '1' AND x.Jour >= '20080101' AND b.IdBordereau IS NULL AND b.FluxXml IS NULL AND b.EtatXml IS NULL)
        """;

    /// <summary>L'annonce coûte autre chose que ce que sa demande facture (TesterAnomalieFacturation) ; un rapport CBC sans l'article qui le facture (TesterArticlesCbc). Les demandes de
    /// radiation d'office (« rd… ») ne facturent rien. <c>@ids</c> : les annonces, séparées par des virgules.</summary>
    internal const string MalFacturees = $"""
        WITH choisies AS (SELECT CONVERT(int, value) AS Id FROM STRING_SPLIT(@ids, ',')),
        demandes AS (
            SELECT b.Id, b.TypeAnnonce, ISNULL(b.Cout, 0) + ISNULL(v.Cout, 0) AS Transmis, d.NumeroDemande, d.CodeFonction
            FROM choisies AS c INNER JOIN edi.Annonce AS b ON b.Id = c.Id INNER JOIN rcs.Action AS a ON a.IdAnnonceBodacc = b.Id
            LEFT JOIN edi.Annonce AS v ON v.Id = b.IdAnnoncePrecedente
            LEFT JOIN rcs.DemandeLiee AS d ON d.IdAction = a.Id AND d.CodeFonction = a.CodeProcessus),
        ecarts AS (
            SELECT d.Id, d.NumeroDemande, d.Transmis, SUM(f.MontantBodacc) AS Facture
            FROM demandes AS d INNER JOIN fac.LigneFacture AS f ON f.NumeroDemande = d.NumeroDemande
            WHERE d.CodeFonction NOT LIKE 'rd%' GROUP BY d.Id, d.NumeroDemande, d.Transmis HAVING SUM(f.MontantBodacc) <> d.Transmis)
        SELECT Id, NumeroDemande, Facture, Transmis, 0 AS Total FROM ecarts
        UNION ALL
        SELECT d.Id, ISNULL(MIN(d.NumeroDemande), ''), NULL, NULL, 0 FROM demandes AS d
        WHERE d.TypeAnnonce = '{AnnoncesBodacc.TypeCbc}' AND d.Id NOT IN (SELECT Id FROM ecarts)
          AND NOT EXISTS (SELECT 1 FROM fac.LigneFacture AS f WHERE f.NumeroDemande = d.NumeroDemande AND f.CodeArticle IN ('26-RIMPO', '836'))
        GROUP BY d.Id ORDER BY Id
        """;

    /// <summary>« D26… facturée 88,00 €, transmise 116,00 € » (AnomalieFacturationBodacc.Libelle).</summary>
    internal static string PhraseFacturation(SqlDataReader r)
        => r["Facture"] is DBNull ? $"{r["NumeroDemande"]} : annonce CBC sans article 26-RIMPO ni 836"
            : $"{r["NumeroDemande"]} facturée {CriteresConsultation.Euros(Convert.ToDecimal(r["Facture"], CultureInfo.InvariantCulture))}, transmise {CriteresConsultation.Euros(Convert.ToDecimal(r["Transmis"], CultureInfo.InvariantCulture))}";

    /// <summary>Ce qu'un bordereau réunit : une ou plusieurs lignes du même type, et la date limite de leurs annonces.</summary>
    internal sealed record Lot(IReadOnlyList<Ligne> Lignes, DateTime JusquAu)
    {
        public string Type => Lignes[0].Type;
    }

    internal sealed record Ecartee(int Id, string Type, string Message);

    /// <summary><paramref name="EstUrgentB"/> : le bordereau B ne porte que des B urgents, son numéro le dit dans le nom de la demande.</summary>
    internal sealed record Prepare(int Id, string Numero, string Type, int Nombre, bool EstUrgentB);

    internal sealed record Preparation(int IdDemande, string NumeroDemande, IReadOnlyList<Prepare> Bordereaux);

    private static async Task<List<int>> ChoisiesAsync(GesteEnCours geste, Lot lot, CancellationToken ct)
    {
        var ids = new List<int>();
        await using var r = await geste.LireAsync($"SELECT s.Id FROM ({AEnvoyer(verrou: true)}) AS s WHERE s.Jour <= @au AND s.Ligne IN (SELECT value FROM STRING_SPLIT(@lignes, ',')) ORDER BY s.Id", ct,
            new SqlParameter("@au", lot.JusquAu.Date), new SqlParameter("@lignes", string.Join(',', lot.Lignes.Select(l => l.Code))));
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    /// <summary>L'avis de chaque annonce, contrôlé par le schéma de la DILA. Une annonce refusée va dans <paramref name="ecartees"/>.</summary>
    private static async Task<List<BodaccRedaction.Avis>> RedigerAsync(GesteEnCours geste, string greffe, string type, IEnumerable<int> ids, Func<FamilleBodacc, SchemaBodacc> schema,
        List<Ecartee> ecartees, CancellationToken ct)
    {
        var f = AnnoncesBodacc.FamillesDe(greffe).Single(f => f.TypesBordereau.Contains(type));
        var verifier = AnnoncesBodacc.ValidateurAvis(f, schema(f), geste.Maintenant);
        var avis = new List<BodaccRedaction.Avis>();
        foreach (var id in ids)
            try
            {
                var a = await BodaccRedaction.ComposerAsync(geste, id, greffe, f, ct);
                if (verifier(a.Xml) is { } erreur) throw new InvalidDataException(erreur);
                avis.Add(a);
            }
            catch (Exception e) when (e is InvalidDataException or System.Xml.XmlException) { ecartees.Add(new Ecartee(id, type, e.Message)); }
        return avis;
    }

    /// <summary>
    /// Prépare un bordereau par lot, dans une seule demande BORENV. À l'écran une seule annonce en erreur arrête tout (<paramref name="automatique"/> faux : rien n'est écrit, lire
    /// <paramref name="ecartees"/>) ; le soir elle est écartée seule, comme celle dont la facturation ne tombe pas juste. Null sans rien à préparer.
    /// </summary>
    internal static async Task<(Preparation? Faite, string? Refus)> PreparerAsync(GesteEnCours geste, string greffe, IReadOnlyList<Lot> lots, Func<FamilleBodacc, SchemaBodacc> schema,
        bool automatique, List<Ecartee> ecartees, CancellationToken ct)
    {
        var prets = new List<(Lot Lot, List<BodaccRedaction.Avis> Avis)>();
        foreach (var lot in lots)
        {
            var ids = await ChoisiesAsync(geste, lot, ct);
            if (automatique && ids.Count > 0)
            {
                var fautives = new HashSet<int>();
                await using (var r = await geste.LireAsync(MalFacturees, ct, new SqlParameter("@ids", string.Join(',', ids))))
                    while (await r.ReadAsync(ct))
                        if (fautives.Add(r.GetInt32(0)))
                            ecartees.Add(new Ecartee(r.GetInt32(0), lot.Type, $"incohérence de facturation : {PhraseFacturation(r)}. Corriger la facturation, ou préparer le bordereau à l'écran."));
                ids.RemoveAll(fautives.Contains);
            }
            if (ids.Count == 0) continue;
            var avis = await RedigerAsync(geste, greffe, lot.Type, ids, schema, ecartees, ct);
            if (avis.Count > 0) prets.Add((lot, avis));
        }
        if (prets.Count == 0 || !automatique && ecartees.Count > 0) return (null, null);

        var numeros = new List<string>();
        foreach (var _ in prets)
        {
            var (numero, refus) = await CreationV2.NumeroAsync(geste, "RBOE", geste.Maintenant.Year, ct);
            if (numero is null) return (null, refus);
            numeros.Add(numero);
        }
        bool Urgent(Lot lot) => lot.Lignes.All(l => l.Code == BUrgent);
        var nom = (automatique ? "Auto BORENV " : "") + string.Join(" ", prets.Select((p, i) => numeros[i] + (Urgent(p.Lot) ? " (B urgents)" : "")));
        var (demande, numeroDemande, motif) = await EditionsV2.DemandeProcessusValideeAsync(geste, "BORENV", nom, ct);
        if (numeroDemande is null) return (null, motif);
        var bordereaux = new List<Prepare>();
        foreach (var ((lot, avis), i) in prets.Select((p, i) => (p, i)))
        {
            var id = await geste.InsererAsync("edi.Bordereau", "Id", new Dictionary<string, object?>
            {
                ["IdDemande"] = demande, ["Numero"] = numeros[i], ["TypeBordereau"] = lot.Type, ["NombreAnnonces"] = avis.Count, ["ModeSelection"] = "D",
                ["BorneDebut"] = Jour(Debut), ["BorneFin"] = Jour(lot.JusquAu), ["CreeLe"] = geste.Maintenant, ["XmlCreeLe"] = geste.Maintenant, ["Etat"] = "1",
                ["EtatXml"] = lot.Type is "C" or "CBC" ? "1" : null,   // TypeBordereauRcs.EtatXmlInitial
            }, ct);
            foreach (var a in avis)
                if (await EcrireAvisAsync(geste, a, "IdBordereau = @bord, NumeroBordereau = @numero, Etat = '13', EnvoyeeLe = @le", "Etat IN ('1', '8') AND NumeroBordereau IS NULL", id, numeros[i], ct) != 1)
                    throw new InvalidOperationException($"Annonce {a.Id} déjà prise en charge.");
            bordereaux.Add(new Prepare(id, numeros[i], lot.Type, avis.Count, Urgent(lot)));
        }
        return (new Preparation(demande, numeroDemande, bordereaux), null);
    }

    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static Task<int> EcrireAvisAsync(GesteEnCours geste, BodaccRedaction.Avis a, string champs, string condition, int bordereau, string numero, CancellationToken ct)
        => geste.EcrireAsync($"UPDATE edi.Annonce SET {champs}{(champs.Length > 0 ? ", " : "")}IdentifiantClient = @client, FluxXml = @xml, EtatXml = '1', XmlCreeLe = @le WHERE Id = @id AND {condition}", ct,
            new SqlParameter("@bord", bordereau), new SqlParameter("@numero", numero), new SqlParameter("@le", geste.Maintenant), new SqlParameter("@client", a.Identifiant),
            new SqlParameter("@xml", a.Xml.ToString(SaveOptions.DisableFormatting)), new SqlParameter("@id", a.Id));

    /// <summary>Un bordereau du registre tel qu'il est, réservé pour la transaction. <paramref name="SansAvis"/> : ses annonces dont l'avis n'est pas écrit.</summary>
    internal sealed record Bordereau(int Id, string Numero, string Type, bool EstTransmis, int Nombre, int SansAvis);

    /// <summary>Le bordereau <paramref name="id"/> ; null s'il n'existe pas, son type est null s'il n'est pas du registre.</summary>
    internal static async Task<Bordereau?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT r.Id, r.Numero, r.TypeBordereau, CASE WHEN {NonTransmis} THEN 0 ELSE 1 END AS Transmis,
                   (SELECT COUNT(*) FROM edi.Annonce AS b WHERE b.IdBordereau = r.Id) AS Nombre, (SELECT COUNT(*) FROM edi.Annonce AS b WHERE b.IdBordereau = r.Id AND b.FluxXml IS NULL) AS SansAvis
            FROM edi.Bordereau AS r WITH (UPDLOCK) WHERE r.Support = N'Bodacc' AND r.Id = @id
            """, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? new Bordereau(r.GetInt32(0), r.GetString(1).Trim(), FormeLigne.Texte(r, "TypeBordereau").Trim(), r.GetInt32(3) == 1, r.GetInt32(4), r.GetInt32(5)) : null;
    }

    /// <summary>Récrit tous les avis du bordereau depuis les données d'aujourd'hui, sous une demande BORCOR. Une seule annonce en erreur arrête tout.</summary>
    internal static async Task<(int IdDemande, string? NumeroDemande, string? Refus)> RegenererAsync(GesteEnCours geste, string greffe, Bordereau b, Func<FamilleBodacc, SchemaBodacc> schema,
        List<Ecartee> ecartees, CancellationToken ct)
    {
        var ids = new List<int>();
        await using (var r = await geste.LireAsync("SELECT Id FROM edi.Annonce WITH (UPDLOCK) WHERE IdBordereau = @b ORDER BY Id", ct, new SqlParameter("@b", b.Id)))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        var avis = await RedigerAsync(geste, greffe, TypeActuel(b.Type)!, ids, schema, ecartees, ct);
        if (ecartees.Count > 0) return (0, null, null);
        var (demande, numero, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, "BORCOR", b.Numero.ToUpperInvariant(), ct);
        if (numero is null) return (0, null, refus);
        await geste.EcrireAsync("UPDATE edi.Bordereau SET IdDemande = @d, NombreAnnonces = @n, CreeLe = @le, XmlCreeLe = @le, EtatXml = '1', Etat = '1' WHERE Id = @b", ct,
            new SqlParameter("@d", demande), new SqlParameter("@n", avis.Count), new SqlParameter("@le", geste.Maintenant), new SqlParameter("@b", b.Id));
        foreach (var a in avis) await EcrireAvisAsync(geste, a, "", "IdBordereau = @bord", b.Id, b.Numero, ct);
        return (demande, numero, null);
    }

    /// <summary>Marque les bordereaux pour l'envoi, sous une demande TRANSBOD nommée <paramref name="nom"/>. Rien ne part ici : l'échange du soir les prend, s'il est allumé.</summary>
    internal static async Task<(int IdDemande, string? NumeroDemande, int Annonces, string? Refus)> TransmettreAsync(GesteEnCours geste, IReadOnlyCollection<int> ids, string nom, CancellationToken ct)
    {
        var (demande, numero, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, "TRANSBOD", nom, ct);
        if (numero is null) return (0, null, 0, refus);
        var annonces = 0;
        foreach (var id in ids)
        {
            await geste.EcrireAsync("UPDATE edi.Bordereau SET TransmisLe = @le, EtatXml = '2', Etat = '2' WHERE Id = @b", ct, new SqlParameter("@le", geste.Maintenant.Date), new SqlParameter("@b", id));
            annonces += await geste.EcrireAsync("UPDATE edi.Annonce SET EstElectronique = 1, Etat = '2', TeletransmiseLe = @le WHERE IdBordereau = @b", ct,
                new SqlParameter("@le", geste.Maintenant), new SqlParameter("@b", id));
        }
        return (demande, numero, annonces, null);
    }

    /// <summary>Retire un bordereau jamais transmis ; ses annonces, sans avis ni bordereau, attendent le prochain.</summary>
    internal static async Task<(string? NumeroDemande, string? Refus)> SupprimerAsync(GesteEnCours geste, Bordereau b, CancellationToken ct)
    {
        var (_, numero, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, "XXBORENV", b.Numero.ToUpperInvariant(), ct);
        if (numero is null) return (null, refus);
        await geste.EcrireAsync("UPDATE edi.Annonce SET FluxXml = NULL, XmlCreeLe = NULL, EtatXml = NULL, Etat = '8', NumeroBordereau = NULL, IdBordereau = NULL, EnvoyeeLe = NULL WHERE IdBordereau = @b", ct,
            new SqlParameter("@b", b.Id));
        await geste.EcrireAsync("DELETE FROM edi.Bordereau WHERE Id = @b", ct, new SqlParameter("@b", b.Id));
        return (numero, null);
    }

    // ------------------------------------------------------------------------------------------------ LE SOIR

    internal const string AutoOui = "O", AutoNon = "N", FrequenceNon = "NON", FrequenceSemaine = "QUOTIDIEN_J7", FrequenceLundi = "HEBDO_LUNDI";

    /// <summary>Jusqu'où ce réglage envoie le soir du <paramref name="jour"/> ; null : rien ce soir (BodaccAutoService.DateLimite). Une valeur inconnue n'envoie rien.</summary>
    internal static DateTime? LimiteDuSoir(string reglage, string? valeur, DateTime jour) => (reglage == AutoUrgents, (valeur ?? "").Trim().ToUpperInvariant()) switch
    {
        (true, AutoOui) => jour.Date, (false, FrequenceSemaine) => jour.Date.AddDays(-7), (false, FrequenceLundi) when jour.DayOfWeek == DayOfWeek.Monday => jour.Date, _ => null,
    };

    private static bool EstActif(string reglage, string? valeur) => (reglage == AutoUrgents, (valeur ?? "").Trim().ToUpperInvariant()) is (true, AutoOui) or (false, FrequenceSemaine or FrequenceLundi);

    /// <summary>Les lots du soir, et si l'envoi automatique est réglé (les bordereaux en attente se transmettent alors, même préparés à l'écran).</summary>
    private static async Task<(List<Lot> Lots, bool EstActif)> DuSoirAsync(SqlConnection cn, SqlTransaction? tx, DateTime jour, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("SELECT Code, Valeur FROM soc.Reglage WHERE Code IN (@u, @n, @d, @c)", cn, tx))
        {
            cmd.Parameters.AddRange([new("@u", AutoUrgents), new("@n", AutoNonUrgents), new("@d", AutoDepots), new("@c", AutoCbc)]);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) valeurs[r.GetString(0).Trim()] = r[1] as string;
        }
        return ([.. Lignes.Select(l => (Ligne: l, Limite: LimiteDuSoir(l.Reglage, valeurs.GetValueOrDefault(l.Reglage), jour))).Where(x => x.Limite is not null).Select(x => new Lot([x.Ligne], x.Limite!.Value))],
                valeurs.Any(v => EstActif(v.Key, v.Value)));
    }

    internal static async Task<bool> ADesLotsCeSoirAsync(SqlConnection cn, DateTime jour, CancellationToken ct)
    {
        var (lots, actif) = await DuSoirAsync(cn, null, jour, ct);
        if (!actif) return false;
        await using var cmd = new SqlCommand($"""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM edi.Bordereau AS r WHERE {DuRegistre} AND {NonTransmis} AND EXISTS (SELECT 1 FROM edi.Annonce AS b WHERE b.IdBordereau = r.Id))
                          OR EXISTS (SELECT 1 FROM ({AEnvoyer()}) AS s INNER JOIN OPENJSON(@lots) WITH (Ligne nvarchar(5), Au date) AS l ON l.Ligne = s.Ligne AND s.Jour <= l.Au) THEN 1 ELSE 0 END
            """, cn);
        cmd.Parameters.AddWithValue("@lots", System.Text.Json.JsonSerializer.Serialize(lots.Select(l => new { Ligne = l.Lignes[0].Code, Au = l.JusquAu.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) })));
        return (int)(await cmd.ExecuteScalarAsync(ct))! == 1;
    }

    /// <summary>Le passage du soir dans la transaction de l'appelant : préparer ce que les réglages demandent, puis transmettre tout ce qui attend.</summary>
    internal static async Task SoirAsync(GesteEnCours geste, string greffe, Func<FamilleBodacc, SchemaBodacc> schema, List<string> erreurs, CancellationToken ct)
    {
        var (lots, actif) = await DuSoirAsync(geste.Base, geste.Transaction, geste.Maintenant, ct);
        if (!actif) return;
        var ecartees = new List<Ecartee>();
        // Un schéma illisible retient sa famille, pas les autres. La Polynésie n'a pas de bordereau C (AnnoncesBodacc.FamillesPolynesie).
        var prets = new List<Lot>();
        foreach (var f in AnnoncesBodacc.FamillesDe(greffe))
        {
            var siens = lots.Where(l => f.TypesBordereau.Contains(l.Type)).ToList();
            if (siens.Count == 0) continue;
            try { AnnoncesBodacc.ValidateurAvis(f, schema(f), geste.Maintenant); prets.AddRange(siens); }
            catch (SchemaIllisibleException e) { erreurs.Add($"BODACC {f.Nom} : {e.Message} Ses annonces attendent leur bordereau."); }
        }
        if ((await PreparerAsync(geste, greffe, prets, schema, automatique: true, ecartees, ct)).Refus is { } refus) throw new InvalidOperationException(refus);
        erreurs.AddRange(ecartees.Select(e => $"BODACC {e.Type}, annonce {e.Id} : {e.Message}"));

        var attente = new List<int>();
        await using (var r = await geste.LireAsync($"""
            SELECT r.Id, r.Numero, (SELECT COUNT(*) FROM edi.Annonce AS b WHERE b.IdBordereau = r.Id AND b.FluxXml IS NULL) AS SansAvis
            FROM edi.Bordereau AS r WITH (UPDLOCK) WHERE {DuRegistre} AND {NonTransmis} AND EXISTS (SELECT 1 FROM edi.Annonce AS b WHERE b.IdBordereau = r.Id) ORDER BY r.Id
            """, ct))
            while (await r.ReadAsync(ct))
                if (r.GetInt32(2) == 0) attente.Add(r.GetInt32(0));
                else erreurs.Add($"BODACC, bordereau {r.GetString(1).Trim()} : {r.GetInt32(2)} annonce(s) sans avis. Le régénérer avant de le transmettre.");
        if (attente.Count == 0) return;
        if ((await TransmettreAsync(geste, attente, $"Auto TRANSBOD {Jour(geste.Maintenant)}", ct)).Refus is { } motif) throw new InvalidOperationException(motif);
    }
}

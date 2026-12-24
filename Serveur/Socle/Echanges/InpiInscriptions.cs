using System.Globalization;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Echanges.InpiXsd;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// LES INSCRIPTIONS TRANSMISES À L'INPI (EDI INPI_SUPDOUBLE_IMR, lot 15 du plan-9ec7f16d, 24/12/2026) : chaque inscription au registre part avec le PDF de sa liasse (feuillet 2 ou
// déclaration des bénéficiaires), 3 184 en 2025 dans RIG_DEV. RIG v2 : EdiINPISupDoubleOrig\InpiSupdoubleImr\INPISupDoubleOrigImrEdiSortant.cs, et les deux méthodes « inscriptionRcs »
// de Xsd\INPISupDoubleOrigBordereauXml.cs et INPISupDoubleOrigDemandeArchivageXml.cs. L'extraction, le zip et la transmission sont ceux des dépôts (InpiImr.cs). Rien n'est envoyé.
public static partial class DepotsInpi
{
    public const string CodeEdiInscriptions = "INPI_SUPDOUBLE_IMR", ParametreVersementLiasses = "INPI_SUPDOUBLE_ID_VERSEMENT_LIASSES";

    private static readonly GenreInpi Inscriptions = new(CodeEdiInscriptions, "FORMALITE", "ITDI_ID_INSRC", """
        UPDATE i SET EtatInpi = '2' FROM rcs.InscriptionRegistre i
        WHERE i.Id = @a AND i.EtatInpi = '1' AND EXISTS (SELECT 1 FROM rcs.Action a JOIN v2.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe WHERE a.IdInscriptionRegistre = i.Id AND p.PSSGC_VIDI_GUID_LIASSE = @guid);
        IF @@ROWCOUNT <> 1 THROW 50001, 'Inscription modifiée depuis son extraction.', 1;
        """, async (baseGreffe, id, guid, demande, ct) =>
        {
            var pdf = await ReprisePiecesDepot.LireGedAsync(baseGreffe, null, guid, ct, "FORMALITE") ?? throw new InvalidDataException($"Inscription {id} : le PDF de la liasse est absent de la GED du greffe.");
            // La page de garde d'une déclaration de bénéficiaires (« J ») ne part pas (FDDA 16201).
            var beneficiaires = demande.identifiantDocument.identifiantFormalite?.numeroDeLiasse?.StartsWith('J') == true;
            using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
            if (document.PageCount <= (beneficiaires ? 1 : 0)) throw new InvalidDataException($"Inscription {id} : aucune page utile dans le PDF de la liasse.");
            return beneficiaires ? SansPremierePage(pdf) : pdf;
        });

    /// <summary>
    /// _InscriptionsRcsAExtraire (:200-330) : « à envoyer », la liasse numérisée, d'un dossier au SIREN définitif. Une formalité et la déclaration de bénéficiaires faite avec elle
    /// (DEMANDE.ID_ACTION_2) partent ensemble ou pas du tout ; une déclaration isolée part seule.
    /// </summary>
    public static async Task<IReadOnlyList<int>> InscriptionsAExtraireAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        var ids = new List<int>();
        await using var cmd = new SqlCommand("""
            WITH prete AS (
                SELECT a.Id IdAction, a.IdDossier, a.CodeProcessus, i.Id, i.TypeInscription
                FROM rcs.Action a JOIN rcs.InscriptionRegistre i ON i.Id = a.IdInscriptionRegistre JOIN v2.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe JOIN rcs.Dossier d ON d.Id = a.IdDossier
                WHERE i.EtatInpi = '1' AND i.EstEnvoyeeInpi = 0 AND p.PSSGC_VIDI_GUID_LIASSE IS NOT NULL AND d.EstSirenProvisoire = 0 AND d.Siren IS NOT NULL AND d.Siren NOT IN ('', '000000000')
                  AND (i.TypeInscription IN ('I', 'S', 'C', 'M', 'R') AND i.DateFormalite >= '20180607' AND d.TypeRcs NOT IN ('AC', 'I1', 'I2')
                       OR i.TypeInscription = 'B' AND i.DateFormalite >= '20200214' AND EXISTS (SELECT 1 FROM rcs.InscritMoral m WHERE m.IdDossier = d.Id)))
            SELECT f.Id FROM prete f JOIN v2.DEMANDE q ON q.DMND_ID_ACTRC = f.IdAction AND q.DMND_CODE_PROSS = f.CodeProcessus
            WHERE f.TypeInscription <> 'B' AND (q.DMND_ID_ACTION_2 IS NULL OR EXISTS (SELECT 1 FROM rcs.Action b JOIN rcs.InscriptionRegistre i ON i.Id = b.IdInscriptionRegistre JOIN v2.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = b.IdPassageCfe
                WHERE b.Id = q.DMND_ID_ACTION_2 AND i.TypeInscription = 'B' AND i.EtatInpi = '1' AND i.EstEnvoyeeInpi = 0 AND i.DateFormalite >= '20200214' AND p.PSSGC_VIDI_GUID_LIASSE IS NOT NULL))
            UNION SELECT b.Id FROM prete b JOIN v2.DEMANDE q ON q.DMND_ID_ACTION_2 = b.IdAction JOIN prete f ON f.IdAction = q.DMND_ID_ACTRC WHERE b.TypeInscription = 'B' AND f.TypeInscription <> 'B'
            UNION SELECT b.Id FROM prete b JOIN v2.DEMANDE q ON q.DMND_ID_ACTRC = b.IdAction AND q.DMND_CODE_PROSS = b.CodeProcessus WHERE b.TypeInscription = 'B'
            ORDER BY 1;
            """, baseGreffe) { CommandTimeout = 600 };
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    internal static async Task<IReadOnlyList<int>> InscriptionsRestantesAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, CancellationToken ct)
        => await SansFluxPretAsync(commune, CodeEdiInscriptions, greffe, await InscriptionsAExtraireAsync(baseGreffe, ct), ct);

    public static async Task<BilanDepotsInpi> ExtraireInscriptionsAsync(SqlConnection baseGreffe, SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe,
        ReglagesDepotsInpi reglages, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (ids, erreurs, extraites) = (await InscriptionsRestantesAsync(baseGreffe, commune, greffe, ct), new List<string>(), 0);
        foreach (var id in ids)
        {
            var i = await LireInscriptionAsync(baseGreffe, id, ct);
            if (i is null) { erreurs.Add($"Impossible de charger l'inscription d'id {id} sur le greffe {greffe}"); continue; }
            if (await ExtraireDocumentAsync(commune, ouvrirCommune, Inscriptions, greffe, new(id, $"Inscription {id}", i.Guid, "Le feuillet 2 de la liasse est introuvable.", () => BordereauAsync(baseGreffe, i, greffe, reglages, ct),
                    (idFlux, bordereau, pdf, le) => Demande(i, Codes(reglages, greffe), reglages, idFlux, bordereau, pdf, greffe, le), i.Referencer), reglages, maintenant, erreurs, ct)) extraites++;
        }
        return new BilanDepotsInpi(ids.Count, extraites, erreurs);
    }

    public static Task<IReadOnlyList<FichierInpiConstruit>> ConstruireInscriptionsAsync(SqlConnection baseGreffe, SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe,
        ReglagesDepotsInpi reglages, string? dossierSortie, Func<DateTime> maintenant, CancellationToken ct)
        => ConstruireAsync(Inscriptions, baseGreffe, commune, ouvrirCommune, greffe, reglages, dossierSortie, maintenant, ct);

    /// <summary>L'inscription, sa formalité et la liasse faite avec elle : <paramref name="Avec"/> est la déclaration de bénéficiaires d'une formalité, ou la formalité d'une déclaration.</summary>
    internal sealed record Inscription(int Id, string Type, DateTime DateFormalite, string NumeroChrono, string Guid, string? TypeLiasse, string? NumeroLiaison, int IdDossier, string TypeRcs, string NumeroGestion, string? Siren,
        bool Physique, DateTime? DateDepot, string? NumeroDepot, bool AvecDeclaration, string? LiasseDeclaration, bool AvecFormalite, string? LiasseFormalite)
    {
        /// <summary>Une mention ou une radiation d'office n'a pas de liasse.</summary>
        public bool Office => Type is "M" or "R" && TypeLiasse == "O";
        public string Liasse => string.IsNullOrWhiteSpace(NumeroLiaison) ? "000000000000" : NumeroLiaison;
        public bool Beneficiaires => !Office && Liasse.StartsWith('J');

        /// <summary>Les références du flux (FDDA 16523 et ReponseInscriptionRcsImr.ToString).</summary>
        public void Referencer(ParametresV2 r)
        {
            var (concomitante, avec) = Office ? ("NON", null) : Beneficiaires ? (AvecFormalite ? "RCS" : "NON", LiasseFormalite) : (AvecDeclaration ? "BE" : "NON", LiasseDeclaration);
            r.Fixer("NumChrono", NumeroChrono).Fixer("Dossier", NumeroGestion).Fixer("Siren", Siren).Fixer("Inscrit", Physique ? "PP" : "PM")
                .Fixer("Liasse", Office ? "Autre" : Beneficiaires ? "MBE" : "RCS").Fixer("Concomitante", concomitante).Fixer("NumeroLiasse", Office ? "Aucune" : Liasse)
                .Fixer("NumeroLiasseConcomitante", string.IsNullOrEmpty(avec) ? "Aucune" : avec);
        }
    }

    internal static async Task<Inscription?> LireInscriptionAsync(SqlConnection baseGreffe, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) i.TypeInscription, i.DateFormalite, i.NumeroChrono, CONVERT(nvarchar(36), p.PSSGC_VIDI_GUID_LIASSE), RTRIM(p.PSSGC_TYPE_LIASSE_CFE), RTRIM(COALESCE(NULLIF(p.PSSGC_NUM_LIAISON, ''), p.PSSGC_NUM_LIAISON_OLD)),
                d.Id, d.TypeRcs, d.NumeroGestion, d.Siren, CASE WHEN EXISTS (SELECT 1 FROM rcs.InscritPhysique h WHERE h.IdDossier = d.Id) THEN 1 ELSE 0 END, x.DateDepot, x.NumeroDepot,
                declaration.action_, declaration.liasse, formalite.action_, formalite.liasse
            FROM rcs.InscriptionRegistre i JOIN rcs.Action a ON a.IdInscriptionRegistre = i.Id JOIN rcs.Dossier d ON d.Id = a.IdDossier JOIN v2.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe LEFT JOIN rcs.Depot x ON x.Id = a.IdDepot
            OUTER APPLY (SELECT TOP (1) q.DMND_ID_ACTION_2 action_, RTRIM(w.PSSGC_NUM_LIAISON) liasse FROM v2.DEMANDE q JOIN rcs.Action b ON b.Id = q.DMND_ID_ACTION_2 LEFT JOIN v2.PASSAGE_CFE w ON w.PSSGC_ID_PSSCF = b.IdPassageCfe
                WHERE q.DMND_ID_ACTRC = a.Id AND q.DMND_CODE_PROSS = a.CodeProcessus ORDER BY q.DMND_ID_DMND) declaration
            OUTER APPLY (SELECT TOP (1) q.DMND_ID_ACTRC action_, RTRIM(w.PSSGC_NUM_LIAISON) liasse FROM v2.DEMANDE q JOIN rcs.Action b ON b.Id = q.DMND_ID_ACTRC LEFT JOIN v2.PASSAGE_CFE w ON w.PSSGC_ID_PSSCF = b.IdPassageCfe
                WHERE q.DMND_ID_ACTION_2 = a.Id ORDER BY q.DMND_ID_DMND) formalite
            WHERE i.Id = @i ORDER BY a.Id;
            """, baseGreffe);
        cmd.Parameters.AddWithValue("@i", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string? T(int c) => r.IsDBNull(c) ? null : r.GetString(c);
        return new(id, T(0)!, r.GetDateTime(1), T(2) ?? "", (T(3) ?? "").ToLowerInvariant(), T(4), T(5), r.GetInt32(6), T(7) ?? "", T(8) ?? "", T(9), r.GetInt32(10) == 1, r.IsDBNull(11) ? null : r.GetDateTime(11), T(12),
            !r.IsDBNull(13), T(14), !r.IsDBNull(15), T(16));
    }

    /// <summary>GetBordereauXml(ediSor, inscriptionRcs, greffe).</summary>
    internal static async Task<(type_fichierBordereau? Bordereau, string? Message)> BordereauAsync(SqlConnection baseGreffe, Inscription i, string greffe, ReglagesDepotsInpi reglages, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(reglages.SchemaBordereau) || !File.Exists(reglages.SchemaBordereau)) return (null, "Le schéma validateur XSD du bordereau XML est inaccessible ou introuvable.");
        var versement = await IdentifiantVersementAsync(baseGreffe, greffe, ParametreVersementLiasses, i.Id, ct);
        if (string.IsNullOrWhiteSpace(versement)) return (null, "L'identifant de versement n'a pas pu être déterminé.");
        var (identification, _, refus) = await IdentificationAsync(baseGreffe, i.IdDossier, i.TypeRcs, i.NumeroGestion, i.Siren, ct);
        if (identification is null) return (null, refus ?? $"Le dossier {i.NumeroGestion} possède ni inscrit PP ni inscrit PM.");
        var nature = i.Type switch
        {
            "I" => "IMP", "S" => "IMS", "C" => "IC", "B" => "MBE",
            "M" => i.TypeLiasse switch { "O" => "PROCOLL", "N" => "NOTIF", _ => "IMOD" },
            "R" => i.TypeLiasse switch { "O" => "RADOFF", "N" => "NOTIF", _ => "RAD" },
            _ => null,
        };
        if (nature is null) return (null, $"Impossible de définir le code nature du profil IMR de l'inscription RCS d'id. {i.Id}");
        var profil = new type_profilIMR { codeNatureIMR = nature };
        if (i.DateDepot is { } le)
        {
            profil.dateDepotActesStatuts = le.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            profil.numeroDepotActesStatuts = i.NumeroDepot!.Substring(6, 6);
        }
        return (new type_fichierBordereau
        {
            version = reglages.Version,
            referenceVersement = new type_referenceVersement { emetteurVersement = greffe, identifiantVersement = versement },
            identificationDossier = identification,
            infoDocument = new type_infoDocument
            {
                dateDepot = i.DateFormalite.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                chronoDepot = Couper(i.NumeroChrono, 50),
                montantRedevance = new type_montantRedevance { typeRedevance = "N" },
                profilDocument = new type_profilDocument { profilIMR = profil },
            },
        }, null);
    }

    /// <summary>AddDemandeArchivageCentralisation(flusor, inscriptionRcs, ...).</summary>
    internal static (type_fichierDemandeArchivageCentralisationDocument? Demande, string? Message) Demande(Inscription i, GreffeInpi codes, ReglagesDepotsInpi reglages, int idFlux, string nomBordereau, string nomPdf, string greffe,
        DateTime maintenant)
    {
        var identifiant = new type_identifiantDocumentEtendu();
        if (i.Office)
        {
            var chrono = i.NumeroChrono.Trim();
            chrono = chrono.Length >= 5 ? chrono[^5..] : "";
            identifiant.identifiantMentionRadiationOffice = new type_identifiantMentionOffice
            {
                codeGreffe = greffe, numeroGestion = i.NumeroGestion, chronoObservation = int.TryParse(chrono, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0 ? chrono : "0",
            };
        }
        else
        {
            identifiant.identifiantFormalite = new type_identifiantFormalite { codeGreffe = greffe, numeroDeLiasse = i.Liasse, numeroGestion = i.NumeroGestion };
            if (i.Beneficiaires ? i.AvecFormalite : i.AvecDeclaration)
            {
                var avec = i.Beneficiaires ? i.LiasseFormalite : i.LiasseDeclaration;
                if (avec is null) return (null, $"Impossible de récupérer la liasse concomitante de l'inscription d'id {i.Id} : sa formalité n'a pas de passage.");
                identifiant.identifiantFormalite.liasseAssociee = new type_liasseAssociee
                {
                    LiasseAssocieeChoice = i.Beneficiaires ? LiasseAssocieeType.numeroDeLiasseRcs : LiasseAssocieeType.numeroDeLiasseMBE, LiasseAssocieeValeur = avec,
                };
            }
        }
        return (Demande(identifiant, codes, reglages, idFlux, nomBordereau, nomPdf, maintenant), null);
    }
}

/// <summary>
/// Les inscriptions transmises à l'INPI, la nuit (20:00 à 06:00 par défaut), comme les dépôts : préparées, puis réunies en zip dans Echanges:DossierSortie. Rien n'est envoyé.
/// ÉTEINT tant que <see cref="CleGreffes"/> est vide. Les réglages sont ceux des dépôts (Echanges:Inpi) ; Echanges:InpiInscriptions:&lt;nom&gt; remplace celui qui diffère.
/// </summary>
public sealed class EnvoiInscriptionsInpi(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string Section = "Echanges:InpiInscriptions", CleGreffes = Section + ":Greffes", CleHeure = Section + ":Heure", CleFin = Section + ":Fin", NomTraitement = "echanges-inpi-inscriptions", Charge = "transmettre";

    private readonly BaseRig commune = commune;

    public override string Nom => NomTraitement;

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        if (!Dans(local.TimeOfDay, Heure(CleHeure, new TimeSpan(20, 0, 0)), Heure(CleFin, new TimeSpan(6, 0, 0)))) return [];
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        return await DepotsInpi.AReunirExisteAsync(cn, greffe.Code, ct, DepotsInpi.CodeEdiInscriptions) || (await DepotsInpi.InscriptionsRestantesAsync(baseGreffe, cn, greffe.Code, ct)).Count > 0 ? [Charge] : [];
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge != Charge) throw ChargeInconnue(charge);
        var (dossier, reglages) = (Dossier(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie), EnvoiDepotsInpi.Lire(Configuration, Section));
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        var bilan = await DepotsInpi.ExtraireInscriptionsAsync(baseGreffe, cn, commune.OuvrirAsync, greffe, reglages, Maintenant, ct);
        var fichiers = await DepotsInpi.ConstruireInscriptionsAsync(baseGreffe, cn, commune.OuvrirAsync, greffe, reglages, dossier, Maintenant, ct);
        return [.. bilan.Erreurs, .. fichiers.SelectMany(f => f.Erreurs)];
    }
}

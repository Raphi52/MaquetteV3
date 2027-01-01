using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// Ou vit un depot dematerialise (EDI-060) : le tronc edi.DepotDemat, ce qui est propre a sa nature (edi.DepotComptes, edi.DemandeRenvoi, edi.MiseAJourAvocat) et ses contenus
/// (edi.DepotContenu). Les ecrans le lisent et le corrigent par la vue de sa nature (edi.ComptesRecus...) ; une ligne NEUVE ecrite dans cette vue se decoupe ici
/// (<see cref="EcransGeneres.GesteEnCours.InsererAsync"/>).
/// </summary>
public static class DepotsDemat
{
    /// <summary>La vue d'une nature : la table qui porte ses lignes, sa nature, la table de ce qui lui est propre et les colonnes de celle-ci.</summary>
    public sealed record Vue(string Table, string Nature, string? Propre = null, IReadOnlySet<string>? ColonnesPropres = null)
    {
        /// <summary>La colonne de edi.DepotContenu qui designe cette ligne.</summary>
        public string Porteur => Table == "edi.EchangeDepot" ? "IdEchangeDepot" : "IdDepotDemat";
    }

    /// <summary>Les contenus tels que recus ou envoyes : une ligne de edi.DepotContenu chacun, dont le nom est la nature.</summary>
    public static readonly IReadOnlySet<string> Contenus = new HashSet<string>(StringComparer.Ordinal) { "Technique", "Fonctionnel", "Paiement", "Complement", "Json", "Analyse", Flux };

    /// <summary>Le seul contenu binaire : le fichier d'un avocat.</summary>
    public const string Flux = "Flux";

    private static readonly HashSet<string> Comptes = new(StringComparer.Ordinal)
    {
        "RaisonSociale", "FormeJuridique", "Contact", "TypeComptes", "Millesime", "DureeExercice", "DateCloture", "EstConfidentiel", "EstResultatConfidentiel", "EstPresentationSimplifiee",
        "EstDispenseAnnexe", "FichierConfidentialite", "FichierResultatConfidentiel", "FichierPresentationSimplifiee", "FichierRapportCommissaire", "FichierBordereauMandataire", "NumeroSignature",
        "DetenteurSignature", "EstPurge", "ReponseZippeeLe", "EtatAnalyse", "AnalyseLe", "ValideAutoLe", "IdCompteValidation",
    };

    private static readonly HashSet<string> Renvoi = new(StringComparer.Ordinal) { "DateAudienceInitiale", "DateRenvoiDemandee", "IdAudienceChoisie", "DatePrononce", "AccuseRetourLe" };

    private static readonly HashSet<string> Avocat = new(StringComparer.Ordinal)
    {
        "TypeMaj", "TypeIntervenant", "EstPersonnePhysique", "Nom", "Prenom", "FormeJuridique", "Denomination", "CnbfStructure", "IdAdresse", "Telephone", "Telephone2", "Telephone3",
        "Fax", "Fax2", "Fax3", "Courriel", "Courriel2", "Courriel3",
    };

    private static readonly Dictionary<string, Vue> Vues = new(StringComparer.Ordinal)
    {
        ["edi.ComptesRecus"] = new("edi.DepotDemat", "Comptes", "edi.DepotComptes", Comptes),
        ["edi.LiasseRecue"] = new("edi.DepotDemat", "Liasse"),
        ["edi.ActesRecus"] = new("edi.DepotDemat", "Actes"),
        ["edi.SureteRecue"] = new("edi.DepotDemat", "Surete"),
        ["edi.NotificationRecue"] = new("edi.DepotDemat", "Notification"),
        ["edi.ReponseNotificationRecue"] = new("edi.DepotDemat", "ReponseNotification"),
        ["edi.DepotMandataire"] = new("edi.DepotDemat", "Mandataire"),
        ["edi.EnrolementRecu"] = new("edi.DepotDemat", "Enrolement"),
        ["edi.AvocatRecu"] = new("edi.DepotDemat", "Avocat", "edi.MiseAJourAvocat", Avocat),
        ["edi.RenvoiRecu"] = new("edi.DepotDemat", "Renvoi", "edi.DemandeRenvoi", Renvoi),
        ["edi.ConclusionsRecues"] = new("edi.DepotDemat", "Conclusions"),
        ["edi.DepotTribunalDigital"] = new("edi.DepotDemat", "TribunalDigital"),
        ["edi.DemandeSiteWeb"] = new("edi.DepotDemat", "SiteWeb"),
        ["edi.DivergenceRecue"] = new("edi.DepotDemat", "Divergence"),
        ["edi.MessageFormalite"] = new("edi.EchangeDepot", "Formalite"),
        ["edi.MessageComptes"] = new("edi.EchangeDepot", "Comptes"),
    };

    /// <summary>La vue <paramref name="table"/>, ou rien si c'est une table ordinaire.</summary>
    public static Vue? De(string table) => Vues.GetValueOrDefault(table);

    /// <summary>Le numero que portent le dossier de travail de ce depot et ses flux (RigId) : celui de RIG v2 s'il en vient. Un numero de la V3 (dix millions et plus) n'est jamais un numero de RIG v2.</summary>
    internal static async Task<int> NumeroDossierAsync(SqlConnection baseGreffe, SqlTransaction? transaction, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT NumeroDossier FROM edi.DepotDemat WHERE Id = @id", baseGreffe, transaction);
        cmd.Parameters.AddWithValue("@id", id);
        return await cmd.ExecuteScalarAsync(ct) as int? ?? id;
    }
}

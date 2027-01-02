using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Relances des sociétés sans activité » (PROC_SSAC2A ; SSAC2A de RIG v2, « Surveillance créée sans activité + 2 ans », lot 32 du plan-30d57fd7, 02/01/2027) : les sociétés immatriculées
/// sans activité depuis deux ans et jamais relancées. « Relances des surveillances » ne les propose pas : cette nature n'a ni groupe de surveillances, ni délai, ni courrier réglés (RIG_DEV).
/// SOURCE : ULT_0REQS2A.cls et ULT_0DILCOL.cls (relance 1). Sa relance 2, « liste seule », n'a aucun document et n'a jamais servi (210 relances sur 210 sont des premières) : non reprise.
/// L'écriture : EcrivainRelancesSansActivite.cs.
/// </summary>
internal sealed class LecteurRelancesSansActivite : IRechercheEcran
{
    public string Procedure => "PROC_SSAC2A";

    internal const string CriterePeriode = "Deux ans atteints entre (jusqu'à aujourd'hui par défaut)", CritereDelai = "Délai supplémentaire (mois)", CritereNumeros = "Numéros de gestion (du | au)";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePeriode, CritereDelai, CritereNumeros];

    /// <summary>Une société à relancer.</summary>
    internal sealed record Societe(int IdDossier, string Numero, string Designation, DateTime Immatriculation);

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (sql, parametres, refus) = Requete(c => recherche.Critere(c), recherche.Texte, aujourdhui, plafond);
        return refus is not null ? new LignesLues([], 0) : await LectureEcran.LireAsync(baseGreffe, sql, r =>
        {
            var s = Lue(r);
            return new LigneLue($"{s.Designation} · {FormeLigne.NumeroGestion(s.Numero)}", $"immatriculée le {FormeLigne.Date(s.Immatriculation)} · deux ans le {FormeLigne.Date(s.Immatriculation.AddYears(2))}", "Jamais relancées", "AFaire", [])
            { Id = FormeLigne.Texte(r, "Id") };
        }, ct, parametres);
    }

    internal static Societe Lue(SqlDataReader r) => new(r.GetInt32(0), FormeLigne.Texte(r, "NumeroGestion").Trim(), FormeLigne.Texte(r, "Designation").Trim(), r.GetDateTime(3));

    /// <summary>La requête de la liste, la même quand la relance se joue (<paramref name="ids"/> : les sociétés cochées, relues).</summary>
    internal static (string Sql, SqlParameter[] Parametres, string? Refus) Requete(Func<string, string?> critere, string? texte, DateTime aujourdhui, int plafond, IReadOnlyCollection<int>? ids = null)
    {
        static (string, string) Bornes(string? saisie) => (saisie ?? "").Split('|') is var b && b.Length > 1 ? (b[0].Trim(), b[1].Trim()) : (b[0].Trim(), "");
        var (duTexte, auTexte) = Bornes(critere(CriterePeriode));
        var (du, au) = (CriteresConsultation.Date(duTexte), CriteresConsultation.Date(auTexte));
        if (duTexte.Length > 0 && du is null || auTexte.Length > 0 && au is null) return ("", [], "Cette date n'est pas valide.");
        if (du > (au ?? aujourdhui.Date)) return ("", [], "La date de fin est avant la date de début.");
        var delaiTexte = critere(CritereDelai)?.Trim() ?? "";
        if (!int.TryParse(delaiTexte.Length == 0 ? "0" : delaiTexte, out var delai) || delai is < 0 or > 120) return ("", [], "Saisissez un nombre de mois entre 0 et 120.");

        var filtres = new FiltresRecherche();
        if (du is { } debut) filtres.Ajouter("DATEADD(month, @delai, DATEADD(year, 2, s.DateImmatriculation)) >= @du", ("@du", debut));
        var (premier, dernier) = Bornes(critere(CritereNumeros)?.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant());
        if (premier.Length > 0) filtres.Ajouter("s.NumeroGestion >= @premier", ("@premier", premier));
        if (dernier.Length > 0) filtres.Ajouter("s.NumeroGestion <= @dernier", ("@dernier", dernier));
        if (!string.IsNullOrWhiteSpace(texte)) filtres.Ajouter("s.NumeroGestion LIKE @texte OR e.Denomination LIKE @texte OR s.Siren LIKE @texte", ("@texte", FormeLigne.Contient(texte)));
        if (ids is not null) filtres.Ajouter($"s.Id IN ({string.Join(", ", ids.DefaultIfEmpty(0))})");
        return ($"""
            SELECT TOP (@plafond) s.Id, s.NumeroGestion, RTRIM(e.Denomination) AS Designation, s.DateImmatriculation, COUNT(*) OVER () AS Total
            FROM rcs.Dossier AS s JOIN rcs.InscritMoral AS m ON m.IdDossier = s.Id LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
            WHERE s.Genre = N'Rcs' AND s.EstSansActivite = 1 AND s.DateRadiation IS NULL AND s.DateCessation IS NULL AND s.DateFormaliteCessation IS NULL AND ISNULL(m.EstDissoute, 0) = 0
              AND s.TypeRcs NOT IN ('A2', 'B2', 'C2', 'D2') AND s.ProcedureCollective IS NULL
              AND DATEADD(month, @delai, DATEADD(year, 2, s.DateImmatriculation)) <= @au
              AND NOT EXISTS (SELECT 1 FROM rcs.Action AS a JOIN rcs.Diligence AS g ON g.IdActionRcs = a.Id
                              WHERE a.IdDossier = s.Id AND g.NatureDiligence = N'SSAC2A' AND g.EtatDiligence = N'1' AND g.EtatRelance > N'0')
              {filtres.EnSuite}
            ORDER BY s.NumeroGestion, s.Id
            """, filtres.Parametres([new SqlParameter("@plafond", plafond), new SqlParameter("@delai", delai), new SqlParameter("@au", au ?? aujourdhui.Date)]), null);
    }
}

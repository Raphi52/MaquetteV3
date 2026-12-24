using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les lignes de « Retours du casier judiciaire » (PROC_TRCJNRET ; lot 24 du plan-9ec7f16d) : les demandes de bulletin n° 2 revenues du casier national (CSRJD_RETOUR_CJN), celles qu'aucune liste ne porte en tete.
/// « Édité » : une demande TRCJNRET posee depuis le retour ; celle de la V3 dit quels casiers elle porte (DMNED_PARAMETRE_GENERATION, CASIERS), celle de RIG v2 les portait tous. Le geste : EcrivainRetoursCasier.cs.
/// </summary>
internal sealed class LecteurRetoursCasier : IRechercheEcran
{
    public string Procedure => "PROC_TRCJNRET";

    internal const string CritereNumero = "Numéro de casier", CriterePatronyme = "Patronyme", CritereJour = "Date de retour";
    internal const string Neant = "Casier néant", Juge = "À communiquer au juge", Rejet = "Demande rejetée";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereNumero, CriterePatronyme, CritereJour];

    private const string Requete = """
        SELECT TOP (@plafond) c.CSRJD_ID_CSRJD, c.CSRJD_NUM_CHRONO, c.CSRJD_PATRONYME, c.CSRJD_PRENOMS_ETAT_CIVIL, c.CSRJD_CODE_MOTIF, c.CSRJD_ETAT_CJN, c.CSRJD_RETOUR_CJN, d.NumeroGestion, l.Liste, COUNT(*) OVER () AS Total
        FROM v2.CASIER_JUDICIAIRE AS c
        LEFT JOIN rcs.Action AS a ON a.Id = c.CSRJD_ID_ACTRC LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier
        OUTER APPLY (SELECT MIN(m.DMND_DATE_CREATION) AS Liste FROM v2.DEMANDE AS m
                     WHERE m.DMND_CODE_PROSS = 'TRCJNRET' AND m.DMND_DATE_CREATION >= c.CSRJD_RETOUR_CJN
                       AND (NOT EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = m.DMND_ID_DMND)
                            OR EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = m.DMND_ID_DMND
                                         AND REPLACE(CONVERT(varchar(max), e.DMNED_PARAMETRE_GENERATION), '"', ',') LIKE CONCAT('%,', c.CSRJD_ID_CSRJD, ',%')))) AS l
        WHERE c.CSRJD_RETOUR_CJN IS NOT NULL AND c.CSRJD_ETAT_CJN IN ('2', '3', '8') AND /*filtres*/
        ORDER BY CASE WHEN l.Liste IS NULL THEN 0 ELSE 1 END, c.CSRJD_RETOUR_CJN DESC, c.CSRJD_ID_CSRJD DESC
        """;

    // La file : trois mois de retours ; la recherche prend toutes les annees.
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "c.CSRJD_RETOUR_CJN >= DATEADD(month, -3, @j)", StringComparison.Ordinal), Ligne, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@j", aujourdhui.Date));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("c.CSRJD_NUM_CHRONO = @t OR c.CSRJD_PATRONYME LIKE @c", ("@t", LecteurCorrectionCasier.NumeroCasier(recherche.Texte, aujourdhui) ?? recherche.Texte.Trim()), ("@c", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereNumero) is { } n) f.Ajouter("c.CSRJD_NUM_CHRONO = @n", ("@n", LecteurCorrectionCasier.NumeroCasier(n, aujourdhui) ?? n.Trim()));
        if (recherche.Critere(CriterePatronyme) is { } p) f.Ajouter("c.CSRJD_PATRONYME LIKE @p", ("@p", FormeLigne.Contient(p)));
        if (recherche.Critere(CritereJour) is { } jour && CreationV2.Date(jour) is { } j) f.Ajouter("c.CSRJD_RETOUR_CJN >= @j AND c.CSRJD_RETOUR_CJN < DATEADD(day, 1, @j)", ("@j", j));
        return f.Vide ? LireAsync(baseGreffe, aujourdhui, plafond, ct)
            : LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "1 = 1" + f.EnSuite, StringComparison.Ordinal), Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var liste = FormeLigne.DateDe(r, "Liste");
        return new LigneLue($"{FormeLigne.Texte(r, "CSRJD_PATRONYME")} {FormeLigne.Texte(r, "CSRJD_PRENOMS_ETAT_CIVIL")}".Trim(),
            FormeLigne.Joindre($"casier {FormeLigne.Texte(r, "CSRJD_NUM_CHRONO")}", FormeLigne.Texte(r, "NumeroGestion") is { Length: > 0 } g ? g : null, FormeLigne.Texte(r, "CSRJD_CODE_MOTIF") == "IRAC" ? "agent commercial" : null,
                $"revenu le {FormeLigne.Date(FormeLigne.DateDe(r, "CSRJD_RETOUR_CJN"))}", liste is null ? null : $"liste éditée le {FormeLigne.Date(liste)}"),
            FormeLigne.Texte(r, "CSRJD_ETAT_CJN") switch { "2" => Rejet, "3" => Juge, _ => Neant }, liste is null ? "AFaire" : "Validee", []) { Id = FormeLigne.Texte(r, "CSRJD_ID_CSRJD") };
    }
}

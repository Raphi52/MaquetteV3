using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les lignes de « Retours du casier judiciaire » (PROC_TRCJNRET ; lot 24 du plan-9ec7f16d) : les demandes de bulletin n° 2 revenues du casier national (RecueLe), celles qu'aucune liste ne porte en tete.
/// « Édité » : une demande TRCJNRET posee depuis le retour ; celle de la V3 dit quels casiers elle porte (DMNED_PARAMETRE_GENERATION, CASIERS), celle de RIG v2 les portait tous. Le geste : EcrivainRetoursCasier.cs.
/// </summary>
internal sealed class LecteurRetoursCasier : IRechercheEcran
{
    public string Procedure => "PROC_TRCJNRET";

    internal const string CritereNumero = "Numéro de casier", CriterePatronyme = "Patronyme", CritereJour = "Date de retour";
    internal const string Neant = "Casier néant", Juge = "À communiquer au juge", Rejet = "Demande rejetée";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereNumero, CriterePatronyme, CritereJour];

    private const string Requete = """
        SELECT TOP (@plafond) c.Id, c.Numero, c.Patronyme, c.Prenoms, c.Registre, c.Etat, c.RecueLe, d.NumeroGestion, l.Liste, COUNT(*) OVER () AS Total
        FROM rcs.DemandeCasierNommee AS c
        LEFT JOIN rcs.Action AS a ON a.Id = c.IdAction LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier
        OUTER APPLY (SELECT MIN(m.DMND_DATE_CREATION) AS Liste FROM v2.DEMANDE AS m
                     WHERE m.DMND_CODE_PROSS = 'TRCJNRET' AND m.DMND_DATE_CREATION >= c.RecueLe
                       AND (NOT EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = m.DMND_ID_DMND)
                            OR EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = m.DMND_ID_DMND
                                         AND REPLACE(CONVERT(varchar(max), e.DMNED_PARAMETRE_GENERATION), '"', ',') LIKE CONCAT('%,', c.Id, ',%')))) AS l
        WHERE c.RecueLe IS NOT NULL AND c.Etat IN ('2', '3', '8') AND /*filtres*/
        ORDER BY CASE WHEN l.Liste IS NULL THEN 0 ELSE 1 END, c.RecueLe DESC, c.Id DESC
        """;

    // La file : trois mois de retours ; la recherche prend toutes les annees.
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "c.RecueLe >= DATEADD(month, -3, @j)", StringComparison.Ordinal), Ligne, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@j", aujourdhui.Date));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("c.Numero = @t OR c.Patronyme LIKE @c", ("@t", LecteurCorrectionCasier.NumeroCasier(recherche.Texte, aujourdhui) ?? recherche.Texte.Trim()), ("@c", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereNumero) is { } n) f.Ajouter("c.Numero = @n", ("@n", LecteurCorrectionCasier.NumeroCasier(n, aujourdhui) ?? n.Trim()));
        if (recherche.Critere(CriterePatronyme) is { } p) f.Ajouter("c.Patronyme LIKE @p", ("@p", FormeLigne.Contient(p)));
        if (recherche.Critere(CritereJour) is { } jour && CreationV2.Date(jour) is { } j) f.Ajouter("c.RecueLe >= @j AND c.RecueLe < DATEADD(day, 1, @j)", ("@j", j));
        return f.Vide ? LireAsync(baseGreffe, aujourdhui, plafond, ct)
            : LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "1 = 1" + f.EnSuite, StringComparison.Ordinal), Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var liste = FormeLigne.DateDe(r, "Liste");
        return new LigneLue($"{FormeLigne.Texte(r, "Patronyme")} {FormeLigne.Texte(r, "Prenoms")}".Trim(),
            FormeLigne.Joindre($"casier {FormeLigne.Texte(r, "Numero")}", FormeLigne.Texte(r, "NumeroGestion") is { Length: > 0 } g ? g : null, FormeLigne.Texte(r, "Registre") == "IRAC" ? "agent commercial" : null,
                $"revenu le {FormeLigne.Date(FormeLigne.DateDe(r, "RecueLe"))}", liste is null ? null : $"liste éditée le {FormeLigne.Date(liste)}"),
            FormeLigne.Texte(r, "Etat") switch { "2" => Rejet, "3" => Juge, _ => Neant }, liste is null ? "AFaire" : "Validee", []) { Id = FormeLigne.Texte(r, "Id") };
    }
}

using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>Les lignes de « Parutions au BODACC » (PROC_BODCP ; lot 24 du plan-9ec7f16d) : les ventes parues dont RIG v2 edite le certificat (EditionsALaDemande.EstAEditer), celles sans certificat en tete. Le geste :
/// EcrivainParutionsBodacc.cs.</summary>
internal sealed class LecteurParutionsBodacc : IRechercheEcran
{
    public string Procedure => "PROC_BODCP";

    internal const string CritereGestion = "Numéro de gestion", CritereParution = "N° de parution", CritereJour = "Date de parution";
    internal const string SansCertificat = "Certificat à éditer", AvecCertificat = "Certificat édité";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereGestion, CritereParution, CritereJour];

    private const string Requete = $"""
        SELECT TOP (@plafond) b.BDCCR_ID_BDCRC, b.BDCCR_NUM_PARUTION, b.BDCCR_DATE_PUBLICITE, b.BDCCR_NUMERO_ANNONCE, COALESCE(NULLIF(n.NINSC_NUM_NON_INSCRIT, ''), d.NumeroGestion) AS Numero,
               COALESCE(NULLIF(RTRIM(n.NINSC_DENOMINATION), ''), NULLIF(RTRIM(CONCAT(n.NINSC_PATRONYME, ' ', n.NINSC_PRENOMS)), ''), NULLIF(RTRIM(e.Denomination), ''), RTRIM(CONCAT(e.Patronyme, ' ', e.Prenom))) AS Nom,
               c.Dernier, COUNT(*) OVER () AS Total
        FROM v2.BODACC AS b
        CROSS APPLY (SELECT TOP (1) x.Id, x.IdDossier, x.IdNonInscrit FROM rcs.Action AS x WHERE x.IdAnnonceBodacc = b.BDCCR_ID_BDCRC ORDER BY x.Id) AS a
        LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite LEFT JOIN v2.NON_INSCRIT AS n ON n.NINSC_ID_NINSC = a.IdNonInscrit
        OUTER APPLY (SELECT MAX(m.DMND_DATE_CREATION) AS Dernier FROM v2.DEMANDE AS m WHERE m.DMND_ID_ACTRC = a.Id AND m.DMND_CODE_PROSS = 'BODCP' AND m.DMND_ETAT_DEMANDE = 'V') AS c
        WHERE {EditionsALaDemande.EstAEditer} AND /*filtres*/
        ORDER BY CASE WHEN c.Dernier IS NULL THEN 0 ELSE 1 END, b.BDCCR_DATE_PUBLICITE DESC, b.BDCCR_ID_BDCRC DESC
        """;

    // La file : un an de parutions ; la recherche prend toutes les annees.
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "b.BDCCR_DATE_PUBLICITE >= DATEADD(year, -1, @j)", StringComparison.Ordinal), Ligne, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@j", aujourdhui.Date));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("d.NumeroGestion = @t OR n.NINSC_NUM_NON_INSCRIT = @t OR e.Denomination LIKE @c OR e.Patronyme LIKE @c OR n.NINSC_DENOMINATION LIKE @c OR n.NINSC_PATRONYME LIKE @c",
                ("@t", CriteresConsultation.Numero(recherche.Texte)), ("@c", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereGestion) is { } g) f.Ajouter("d.NumeroGestion = @g OR n.NINSC_NUM_NON_INSCRIT = @g", ("@g", CriteresConsultation.Numero(g)));
        if (recherche.Critere(CritereParution) is { } p) f.Ajouter("b.BDCCR_NUM_PARUTION = @p", ("@p", p.Trim()));
        if (recherche.Critere(CritereJour) is { } jour && CreationV2.Date(jour) is { } j) f.Ajouter("b.BDCCR_DATE_PUBLICITE >= @j AND b.BDCCR_DATE_PUBLICITE < DATEADD(day, 1, @j)", ("@j", j));
        return f.Vide ? LireAsync(baseGreffe, aujourdhui, plafond, ct)
            : LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "1 = 1" + f.EnSuite, StringComparison.Ordinal), Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var edite = FormeLigne.DateDe(r, "Dernier");
        return new LigneLue(FormeLigne.Texte(r, "Nom"), FormeLigne.Joindre(FormeLigne.Texte(r, "Numero"), $"BODACC n° {FormeLigne.Texte(r, "BDCCR_NUM_PARUTION")} du {FormeLigne.Date(FormeLigne.DateDe(r, "BDCCR_DATE_PUBLICITE"))}",
                FormeLigne.Texte(r, "BDCCR_NUMERO_ANNONCE") is { Length: > 0 } a ? $"annonce {a}" : null, edite is null ? null : $"certificat édité le {FormeLigne.Date(edite)}"),
            edite is null ? SansCertificat : AvecCertificat, edite is null ? "AFaire" : "Validee", []) { Id = FormeLigne.Texte(r, "BDCCR_ID_BDCRC") };
    }
}

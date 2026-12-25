using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>Les lignes de « Registres du RCS » (PROC_REGR ; lot 24 du plan-9ec7f16d) : les registres deja edites (demandes REGR), les plus recents en tete. Le geste : EcrivainRegistresRcs.cs.</summary>
internal sealed class LecteurRegistresRcs : IRechercheEcran
{
    public string Procedure => "PROC_REGR";

    internal const string CritereDemande = "N° de demande", CritereJour = "Date d'édition";
    internal const string Chronologique = "Registre chronologique", Depots = "Registre des dépôts d'actes", Certifie = "Registre des formalités certifié",
        Comptes = "Registre des dépôts de comptes", Arrivees = "Registre des arrivées des formalités", Autre = "Autre registre";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDemande, CritereJour];

    private const string Requete = """
        SELECT TOP (@plafond) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_NOM, d.DMND_DATE_CREATION, d.DMND_NOM_UTILISATEUR, d.DMND_ETAT_DEMANDE, l.Modeles, COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        OUTER APPLY (SELECT STRING_AGG(CONVERT(varchar(max), RTRIM(x.LGEDT_CODE_MODELE_DOC)), ' ') AS Modeles FROM v2.LIGNE_EDITION AS x WHERE x.LGEDT_ID_DMND = d.DMND_ID_DMND) AS l
        WHERE d.DMND_CODE_PROSS = 'REGR' AND /*filtres*/
        ORDER BY d.DMND_DATE_CREATION DESC, d.DMND_ID_DMND DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "1 = 1", StringComparison.Ordinal), Ligne, ct, new SqlParameter("@plafond", plafond));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte)) f.Ajouter("d.DMND_NUM_DEMANDE = @t OR d.DMND_NOM LIKE @contient", ("@t", recherche.Texte.Trim()), ("@contient", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereDemande) is { } numero) f.Ajouter("d.DMND_NUM_DEMANDE = @numero", ("@numero", numero.Trim()));
        if (recherche.Critere(CritereJour) is { } jour && CreationV2.Date(jour) is { } j) f.Ajouter("d.DMND_DATE_CREATION >= @j AND d.DMND_DATE_CREATION < DATEADD(day, 1, @j)", ("@j", j));
        return f.Vide ? LireAsync(baseGreffe, aujourdhui, plafond, ct)
            : LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "1 = 1" + f.EnSuite, StringComparison.Ordinal), Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var modeles = FormeLigne.Texte(r, "Modeles");
        var groupe = modeles.Contains("LCHRORC_3", StringComparison.Ordinal) ? Certifie : modeles.Contains("LCHRORC_1", StringComparison.Ordinal) ? Chronologique : modeles.Contains("PDAS_1", StringComparison.Ordinal) ? Depots
            : modeles.Contains("PDCA_1", StringComparison.Ordinal) ? Comptes : modeles.Contains("LRDADF_1", StringComparison.Ordinal) ? Arrivees : Autre;
        var validee = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE") == "V";
        return new LigneLue(FormeLigne.Texte(r, "DMND_NOM") is { Length: > 0 } nom ? nom : groupe,
            FormeLigne.Joindre($"demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}", $"{(validee ? "édité" : "commencé")} le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}", FormeLigne.Texte(r, "DMND_NOM_UTILISATEUR").Split('/')[^1]),
            groupe, validee ? "Validee" : "EnCours", validee ? [0, 1] : [0]) { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
    }
}

using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>Les lignes de « Registres du RCS » (PROC_REGR ; lot 24 du plan-9ec7f16d) : les registres deja edites (demandes REGR, REGE et VCJNETAT), les plus recents en tete. Le geste : EcrivainRegistresRcs.cs.</summary>
internal sealed class LecteurRegistresRcs : IRechercheEcran
{
    public string Procedure => "PROC_REGR";

    internal const string CritereDemande = "N° de demande", CritereJour = "Date d'édition";
    internal const string Chronologique = "Registre chronologique", Depots = "Registre des dépôts d'actes", Certifie = "Registre des formalités certifié",
        Comptes = "Registre des dépôts de comptes", Arrivees = "Registre des arrivées des formalités", Endettement = "Registre général de l'endettement", Casiers = "Casiers judiciaires par état", Autre = "Autre registre";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDemande, CritereJour];

    private const string Requete = """
        SELECT TOP (@plafond) d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Nom AS DMND_NOM, d.CreeLe AS DMND_DATE_CREATION, d.NomAgent AS DMND_NOM_UTILISATEUR, d.Etat AS DMND_ETAT_DEMANDE, l.Modeles, COUNT(*) OVER () AS Total
        FROM rcs.Demande AS d
        OUTER APPLY (SELECT STRING_AGG(CONVERT(varchar(max), RTRIM(x.LGEDT_CODE_MODELE_DOC)), ' ') AS Modeles FROM v2.LIGNE_EDITION AS x WHERE x.LGEDT_ID_DMND = d.Id) AS l
        WHERE d.CodeFonction IN ('REGR', 'REGE', 'VCJNETAT') AND /*filtres*/
        ORDER BY d.CreeLe DESC, d.Id DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "1 = 1", StringComparison.Ordinal), Ligne, ct, new SqlParameter("@plafond", plafond));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte)) f.Ajouter("d.NumeroDemande = @t OR d.Nom LIKE @contient", ("@t", recherche.Texte.Trim()), ("@contient", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereDemande) is { } numero) f.Ajouter("d.NumeroDemande = @numero", ("@numero", numero.Trim()));
        if (recherche.Critere(CritereJour) is { } jour && CreationV2.Date(jour) is { } j) f.Ajouter("d.CreeLe >= @j AND d.CreeLe < DATEADD(day, 1, @j)", ("@j", j));
        return f.Vide ? LireAsync(baseGreffe, aujourdhui, plafond, ct)
            : LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "1 = 1" + f.EnSuite, StringComparison.Ordinal), Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var modeles = FormeLigne.Texte(r, "Modeles");
        var groupe = modeles.Contains("LCHRORC_3", StringComparison.Ordinal) ? Certifie : modeles.Contains("LCHRORC_1", StringComparison.Ordinal) ? Chronologique : modeles.Contains("PDAS_1", StringComparison.Ordinal) ? Depots
            : modeles.Contains("PDCA_1", StringComparison.Ordinal) ? Comptes : modeles.Contains("LRDADF_1", StringComparison.Ordinal) ? Arrivees : modeles.Contains("LENTREE_2", StringComparison.Ordinal) ? Endettement
            : modeles.Contains("ACJNETAT_1", StringComparison.Ordinal) ? Casiers : Autre;
        var validee = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE") == "V";
        return new LigneLue(FormeLigne.Texte(r, "DMND_NOM") is { Length: > 0 } nom ? nom : groupe,
            FormeLigne.Joindre($"demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}", $"{(validee ? "édité" : "commencé")} le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}", FormeLigne.Texte(r, "DMND_NOM_UTILISATEUR").Split('/')[^1]),
            groupe, validee ? "Validee" : "EnCours", validee ? [0, 1] : [0]) { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
    }
}

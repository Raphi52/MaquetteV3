using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>Les lignes de « Registre des procédures collectives » (LISTEPC ; lot 39 du plan-9ec7f16d) : les registres deja edites, les plus recents en tete. Le geste : EcrivainRegistreDesPc.cs.</summary>
internal sealed class LecteurRegistreDesPc : IRechercheEcran
{
    public string Procedure => "PROC_LISTEPC";

    internal const string CritereDemande = "N° de demande", CritereJour = "Date d'édition";
    private const string Edite = "Registre édité", Commence = "Registre commencé";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDemande, CritereJour];

    private const string Requete = """
        SELECT TOP (@plafond) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_DATE_CREATION, d.DMND_NOM_UTILISATEUR, d.DMND_ETAT_DEMANDE, e.Parametre, COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        OUTER APPLY (SELECT TOP (1) CONVERT(nvarchar(max), x.DMNED_PARAMETRE_GENERATION) AS Parametre FROM v2.DEMANDE_EDITION AS x WHERE x.DMNED_ID_DMND = d.DMND_ID_DMND ORDER BY x.DMNED_ID_DMNED) AS e
        WHERE d.DMND_CODE_PROSS = 'LISTEPC' AND /*filtres*/
        ORDER BY d.DMND_DATE_CREATION DESC, d.DMND_ID_DMND DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "1 = 1", StringComparison.Ordinal), Ligne, ct, new SqlParameter("@plafond", plafond));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte)) f.Ajouter("d.DMND_NUM_DEMANDE = @t OR e.Parametre LIKE @contient", ("@t", recherche.Texte.Trim()), ("@contient", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereDemande) is { } numero) f.Ajouter("d.DMND_NUM_DEMANDE = @numero", ("@numero", numero.Trim()));
        if (recherche.Critere(CritereJour) is { } jour && CreationV2.Date(jour) is { } j) f.Ajouter("d.DMND_DATE_CREATION >= @j AND d.DMND_DATE_CREATION < DATEADD(day, 1, @j)", ("@j", j));
        return f.Vide ? LireAsync(baseGreffe, aujourdhui, plafond, ct)
            : LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "1 = 1" + f.EnSuite, StringComparison.Ordinal), Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var parametre = FormeLigne.Texte(r, "Parametre");
        var titre = parametre.Length == 0 ? "" : MoteurModelesHtml.TexteDeParametre(MoteurModelesHtml.ListeParametres(parametre).FirstOrDefault(p => p.Key.Equals("TITREETAT", StringComparison.OrdinalIgnoreCase)).Value ?? "").Trim();
        var validee = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE") == "V";
        return new LigneLue(titre.Length > 0 ? titre : "Registre des procédures collectives",
            FormeLigne.Joindre($"demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}", $"{(validee ? "édité" : "commencé")} le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}", FormeLigne.Texte(r, "DMND_NOM_UTILISATEUR").Split('/')[^1]),
            validee ? Edite : Commence, validee ? "Validee" : "EnCours", validee ? [0, 1] : [0]) { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
    }
}

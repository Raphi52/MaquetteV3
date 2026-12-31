using RigV3.Serveur.Import;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les CREANCES TRANSITOIRES (pcol.CreanceRecue) de « Intégrer des créances » (PROC_INTEGCREANCE, une File : celles qui
/// attendent leur integration), lot 12 du plan « RIG v3 100 % fonctionnel » (27/11/2026). Les gestes : EcrivainIntegrationCreances.cs ;
/// l'integration : CreancesPcV2.cs. Sortie le 03/12/2026 (conv-2336) de LecteurCreancesTransitoires.cs, supprime avec l'ecran
/// « Ajouter une créance » retire de la V3.
///
/// SOURCE (ancien RIG) : CREANCE_TRANSITOIRE (SSDT RigDatabase\dbo\Tables\CREANCE_TRANSITOIRE.sql), ecrite par le formulaire d'ajout
/// (PROC_ADDCREANCE.cs:195-214, :302-315) et par l'import des fichiers des mandataires (INTCREA\0 Integration des fichiers) ;
/// integree quand CRTRA_DATE_INSERTION_RIG est posee (ImportationTerminee, CreanceTransitoire.cs:975-977), en erreur quand
/// CRTRA_NATURE_ERREUR l'est (IntegrationCreances.cs:110-516). Le MODE : CRTRA_CREANCE_IS_CONTESTE (contestation),
/// CRTRA_DEFAUT_REPONSE (defaut de reponse), sinon admission (PROC_ADDCREANCE.cs:203-213 ; eModeIntegrationCreances).
/// « Intégrer » (Creances en attente\OPE_CREANCE_INTEGCREANCE.cs) ne montre que les creances pas encore integrees.
/// ORDRE : les plus recentes d'abord (CRTRA_DATE_CREATION, puis l'identifiant).
/// </summary>
internal static class CreancesTransitoires
{
    internal const string Admission = "Admission", Contestation = "Contestation", DefautReponse = "Défaut de réponse";

    internal static string Requete(bool enAttenteSeulement) => $"""
        SELECT TOP (@plafond) t.Id AS CRTRA_ID_CRTRA, t.NumeroProcedure AS CRTRA_NUM_PC, t.NomCreancier AS CRTRA_NOM_CR, t.RecueLe AS CRTRA_DATE_CREATION, t.IntegreeLe AS CRTRA_DATE_INSERTION_RIG,
               t.NatureErreur AS CRTRA_NATURE_ERREUR, t.EstContestee AS CRTRA_CREANCE_IS_CONTESTE, t.ADefautReponse AS CRTRA_DEFAUT_REPONSE, t.NatureAdmise AS CRTRA_NATURE_CREANCE_ADM, t.Observations AS CRTRA_OBSERVATIONS,
               t.DateActe AS CRTRA_DATE_ACTE, t.NomFichier AS CRTRA_NOM_FICHIER,
               {string.Join(", ", CreancesPcV2.Montants.Select(m => Preventions.Lue("t", "CRTRA_" + m.Suffixe)))},
               COUNT(*) OVER () AS Total
        FROM pcol.CreanceRecue AS t
        WHERE {(enAttenteSeulement ? "t.IntegreeLe IS NULL" : "1 = 1")}
        ORDER BY t.RecueLe DESC, t.Id DESC
        """;

    internal static string Groupe(SqlDataReader r)
        => CriteresConsultation.Vrai(r, "CRTRA_CREANCE_IS_CONTESTE") ? Contestation
           : CriteresConsultation.Vrai(r, "CRTRA_DEFAUT_REPONSE") ? DefautReponse : Admission;

    /// <summary>La somme admise (les sept montants admis, sans le rejete) ; null si aucun n'est saisi.</summary>
    internal static decimal? Admis(SqlDataReader r)
    {
        var lus = CreancesPcV2.Montants.Where(m => m.Suffixe != "REJETE").Select(m => CriteresConsultation.Decimal(r, "CRTRA_" + m.Suffixe)).Where(m => m is not null).ToList();
        return lus.Count == 0 ? null : lus.Sum();
    }

    internal static string Precisions(SqlDataReader r)
    {
        var rejete = CriteresConsultation.Decimal(r, "CRTRA_REJETE");
        var integree = FormeLigne.DateDe(r, "CRTRA_DATE_INSERTION_RIG");
        var erreur = FormeLigne.Texte(r, "CRTRA_NATURE_ERREUR");
        return FormeLigne.Joindre(FormeLigne.Texte(r, "CRTRA_NUM_PC") is { Length: > 0 } pc ? "PC " + pc : "sans PC",
            Admis(r) is { } a ? "admis " + CriteresConsultation.Euros(a) : "aucun montant admis",
            rejete is { } j ? "rejeté " + CriteresConsultation.Euros(j) : null,
            "saisie le " + FormeLigne.Date(FormeLigne.DateDe(r, "CRTRA_DATE_CREATION")),
            integree is { } d ? "intégrée le " + FormeLigne.Date(d) : erreur.Length > 0 ? "erreur : " + erreur : "à intégrer");
    }

    internal static string Nom(SqlDataReader r)
        => FormeLigne.Texte(r, "CRTRA_NOM_CR") is { Length: > 0 } n ? n : "Créance transitoire n° " + FormeLigne.Texte(r, "CRTRA_ID_CRTRA");
}

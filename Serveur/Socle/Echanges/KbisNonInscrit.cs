using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LE KBIS XML D'UN NON-INSCRIT (EDI « KBIS_XML_NI », lot 26 du plan-9ec7f16d, 24/12/2026).
//
// Une personne qui n'est pas au registre mais a une procedure collective : son extrait dit qui elle est, l'adresse de la procedure et ses jugements.
// RIG v2 : NonInscrit.GetKbisXmlNonInscritSansPC (RigMetier\_Dossier\NonInscrit.cs) et ProcedureCollectiveExtended.GetKbisXmlNonInscritAvecPC
// (RigMetier\JUDICIAIRE\ProcedureCollective.cs:4500-4632 et 6220-6265).
//
// ECART VOULU : RIG v2 ne retient que la DERNIERE procedure pour dire qu'un jugement est a venir (dateFuture ecrase a chaque tour) ; un jugement futur de la premiere etait alors
// perdu. Ici, un seul suffit pour que l'extrait reparte le lendemain.
// Banc : tests\EchangesCheck\InfogreffeNonInscrits.cs, face aux extraits que RIG v2 a envoyes.
// ============================================================
internal sealed partial class DossierKbis
{
    /// <summary>Les procedures d'un non-inscrit, par numero croissant : toutes, meme non diffusables (elles tiennent leur rang dans la numerotation des mentions).</summary>
    public List<LigneKbis> Procedures { get; init; } = [];

    /// <param name="id">Le numero de RIG v2 (NINSC_ID_NINSC), celui que portent les procedures.</param>
    public static async Task<DossierKbis?> LireNonInscritAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        Task<List<LigneKbis>> Lire(string sql, IEnumerable<int?>? ids = null) => LigneKbis.LireAsync(cn, null, sql, ct, ids is null ? [("@id", id)] : [("@id", id), ("@ids", string.Join(',', ids.OfType<int>().Distinct()))]);
        if ((await Lire("""
            SELECT Id, Numero AS NumeroGestion, Siren, TypeRcs, DateRadiation, EstMorale, Civilite, Denomination, Sigle, FormeJuridique, Patronyme, NomUsage, Prenoms, DateNaissance,
                   NaissanceNonControlee AS AnneeNaissance, LieuNaissance, DepartementNaissance AS Departement, ArrondissementNaissance AS Arrondissement, PaysNaissance, PaysNaissance AS PaysCommune, Nationalite
            FROM rcs.NonInscrit WHERE Id = @id
            """)).FirstOrDefault() is not { } personne) return null;
        var procedures = await Lire("""
            SELECT p.PRCLL_NUM_PC AS Numero, p.PRCLL_CODE_SOLUTION AS Solution, p.PRCLL_DATE_SOLUTION AS DateSolution, p.PRCLL_CODE_SOLUTION_2 AS SecondeSolution, p.PRCLL_DATE_SOLUTION_2 AS DateSecondeSolution,
                   p.PRCLL_CODE_CLOTURE AS Cloture, p.PRCLL_DATE_CLOTURE AS DateCloture, p.PRCLL_DATE_OUVERTURE AS DateOuverture, p.PRCLL_DATE_SAUVEGARDE AS DateSauvegarde,
                   p.PRCLL_DATE_RETABL_PROF AS DateRetablissement, p.PRCLL_NON_DIFFUSABLE AS EstNonDiffusable, p.PRCLL_EXTERIEUR AS EstExterieure, p.PRCLL_NE_PAS_TRANSFERER AS EstRetenue,
                   p.PRCLL_ID_ADRBS AS IdAdresse, c.R_CODECLOTUR_ARRET_DIFF_INFO AS ArreteLaDiffusion,
                   (SELECT TOP (1) e.EVNPR_DATE FROM v2.EVENEMENT_PROCEDURE AS e WHERE e.EVNPR_ID_PRCLL = p.PRCLL_ID_PRCLL AND e.EVNPR_SURVENU = 1
                       AND (e.EVNPR_CODE_EVE_PRO LIKE '%1LJIS%' OR e.EVNPR_CODE_EVE_PRO LIKE '%1LJS%' OR e.EVNPR_CODE_EVE_PRO LIKE '%1LIJIRS%' OR e.EVNPR_CODE_EVE_PRO LIKE '%1LJIRS%'
                            OR e.EVNPR_CODE_EVE_PRO LIKE '%1LJLS%' OR e.EVNPR_CODE_EVE_PRO LIKE '%4RLJ%') ORDER BY e.EVNPR_NUM_ORDRE, e.EVNPR_ID_EVNPR) AS DateSimplifiee
            FROM v2.PROCEDURE_COLLECTIVE AS p LEFT JOIN v2.CODE_CLOTURE AS c ON c.R_CODECLOTUR_VALEUR = p.PRCLL_CODE_CLOTURE
            WHERE p.PRCLL_ID_NINSC = @id OR p.PRCLL_ID_PRCLL IN (SELECT a.DBTAT_ID_PRCLL FROM v2.DEBITEUR_AUTRE AS a WHERE a.DBTAT_ID_NINSC = @id) ORDER BY p.PRCLL_NUM_PC, p.PRCLL_ID_PRCLL
            """);
        return new DossierKbis
        {
            Dossier = personne, Procedures = procedures,
            Activite = (await Lire($"SELECT a.CodeNaf AS Naf, a.CodeApe AS Ape FROM rcs.Activite AS a WHERE {EtablissementsRcs.DeLInscrit("a", EtablissementsRcs.Dossier(true, "@id"))}")).FirstOrDefault(),
            Adresses = (await Lire($"SELECT {ColonnesAdresse} FROM rcs.Adresse WHERE Id IN {Dans}", procedures.Select(p => p.N("IdAdresse")))).ToDictionary(a => a.N("Id")!.Value),
        };
    }
}

internal sealed partial class ComposeurKbisXml
{
    /// <summary>L'extrait, et s'il y a un jugement a venir : l'extrait se refait alors le lendemain, jusqu'a ce que sa date soit echue.</summary>
    public static (XElement Extrait, bool JugementAVenir) ComposerNonInscrit(DossierKbis tables, ListesKbis listes, string greffe, ReglagesKbis reglages, DateTime jour)
        => new ComposeurKbisXml(tables, listes, greffe, reglages).NonInscrit(jour);

    private (XElement, bool) NonInscrit(DateTime jour)
    {
        var (gestion, siren) = (Numero("NumeroGestion", dossier.T("NumeroGestion"), nonInscrit: true), Siren(dossier.T("Siren")));
        var (mentions, aVenir) = (new List<XElement>(), false);
        for (var rang = 0; rang < t.Procedures.Count; rang++)
        {
            var p = t.Procedures[rang];
            // Une procedure close pour extinction du passif, jointe, exterieure ou retenue n'est plus dite ; elle garde sa centaine de numeros.
            if (p.T("Solution") == "JONC" || p.B("ArreteLaDiffusion") || p.B("EstExterieure") || p.B("EstRetenue")
                || (p.D("DateOuverture") is null && p.D("DateSauvegarde") is null && (p.D("DateRetablissement") is null || p.D("DateCloture") is null))) continue;
            foreach (var (numero, code, date, texte) in Jugements(p))
                if (date > jour.Date) aVenir = true;
                else
                    mentions.Add(X("Observation", T("NumeroChrono", (numero + rang * 100).ToString(C)), T("OrdreAffichage", (numero + rang * 100).ToString(C)), T("TypeAgrege", "JUDICIAIRE"), T("Code", code),
                        B("RevelableExtraits", !p.B("EstNonDiffusable")), J("Date", date), T("Texte", $"Jugement du {l.Tribunal(greffe)} en date du {date.ToString("dd/MM/yyyy", C)}{texte}")));
        }
        var morale = dossier.B("EstMorale");
        // L'adresse est celle de la derniere procedure.
        var adresse = t.Procedures.Count == 0 ? null : X("Etablissement", T("NumeroChrono", "1"), X("EtablissementDansRessort", T("OrdreAffichage", "1"), T("Type", morale ? "SEP" : "PRI"),
            Adresse("Adresse", Lieu(t.Procedures[^1]), false, true) ?? X("Adresse", Code("Pays", l["Pays", "FRA"])), B("Ferme", false)));
        return (X("Dossier", T("VersionSchema", reglages.VersionSchema), X("Identifiant", T("Greffe", greffe), gestion, T("NumeroEnvoi", "1")),
            X("Extrait",
            [
                X("Personne", X("Identifiant", Greffe("Greffe", greffe), gestion), siren is null && Naf(t.Activite) is null ? null : X("DonneesInsee", T("Siren", siren), Naf(t.Activite)),
                    radie ? X("Radiation", J("DateRadiation", dossier.D("DateRadiation")), X("MotifRadiation", T("Code", "R_CF_OBS"), T("Libelle", ""))) : null,
                    X("NonInscrit", morale ? X("PersonneMorale", Morale(dossier.T("Denomination"), dossier.T("Sigle"), dossier.T("FormeJuridique"), false)) : X("PersonnePhysique", Physique(dossier, null)))),
                adresse, .. mentions,
            ])), aVenir);
    }

    /// <summary>ProcedureCollective.GetKBisXmlObservationTous : l'ouverture, les solutions, la cloture. Les numeros sont ceux de RIG v2 (7 et 8 n'y sont pas repris).</summary>
    private static IEnumerable<(int Numero, string Code, DateTime Date, string Texte)> Jugements(LigneKbis p)
    {
        var (ouverture, sauvegarde, cloture) = (p.D("DateOuverture"), p.D("DateSauvegarde"), p.D("DateCloture"));
        if (p.D("DateRetablissement") is not null && ouverture is null && sauvegarde is null)
        {
            yield return (9, "J081", cloture ?? SansDate, ", prononçant la clôture de la procédure de rétablissement professionnel.");
            yield break;
        }
        if (sauvegarde is null && ouverture == p.D("DateSolution")) yield return (1, "J300", ouverture ?? SansDate, ", prononçant l'ouverture de la liquidation judiciaire.");
        else if (sauvegarde is not null && ouverture is null) yield return (1, "J100", sauvegarde.Value, ", prononçant l'ouverture d'une procédure de sauvegarde.");
        else yield return (1, "J200", ouverture ?? SansDate, ", prononçant l'ouverture d'une procédure de redressement judiciaire.");

        DateTime? Solution(Func<string, bool> cherchee) => cherchee(p.T("Solution")) ? p.D("DateSolution") ?? SansDate : cherchee(p.T("SecondeSolution")) ? p.D("DateSecondeSolution") ?? SansDate : null;
        if (Solution(s => s.StartsWith("LJ", StringComparison.Ordinal)) is { } conversion) yield return (2, "J310", conversion, ", prononçant la conversion de la procédure en liquidation judiciaire.");
        if (Solution(s => s.StartsWith("CT", StringComparison.Ordinal)) is { } continuation) yield return (3, "J250", continuation, ", arrêtant le plan de continuation.");
        if (Solution(s => s.StartsWith("CS", StringComparison.Ordinal)) is { } cession) yield return (4, "J350", cession, ", arrêtant le plan de cession.");
        if (p.D("DateSimplifiee") is { } simplifiee) yield return (5, "J410", simplifiee, ", prononçant l'application de la procédure de liquidation judiciaire simplifiée.");
        if (Solution(s => s == "PLSAU") is { } plan) yield return (6, "J150", plan, ", arrêtant le plan de sauvegarde.");
        if (cloture is { } fin)
            yield return p.T("Cloture").ToUpperInvariant() switch
            {
                var c when c.StartsWith("CIA", StringComparison.Ordinal) => (9, "J381", fin, ", prononçant la clôture pour insuffisance d'actif."),
                var c when c.StartsWith("CEP", StringComparison.Ordinal) => (9, "J380", fin, ", prononçant la clôture pour extinction du passif."),
                var c when c.StartsWith("CLORP", StringComparison.Ordinal) => (9, "J081", fin, ", prononçant la clôture de la procédure de rétablissement professionnel."),
                _ => (9, "J983", fin, ", prononçant la clôture de la procédure."),
            };
    }
}

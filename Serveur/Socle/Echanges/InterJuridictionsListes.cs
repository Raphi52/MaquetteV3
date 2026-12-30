using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES LISTES DU GREFFE (INTERJCT_PARAJUD) ET LES AUDIENCES SUPPRIMÉES (INTERJCT_AUDIENC_SUP), lot 18 du plan-30d57fd7 ; la forme et l'échange : InterJuridictions.cs.
//
// Les listes : EdiINTERJCTparametresEdiSortant.cs. Un seul flux par soir, avec les codes que le partenaire n'a pas encore et huit lignes fixes ; un code part s'il n'a jamais été envoyé, si une affaire l'a remis
// à envoyer (Travail.Employer), ou si son libellé a changé (edi.EnvoiListe).
// ============================================================
public static partial class InterJuridictions
{
    /// <summary>« edi.EquivalenceCode.Partenaire » : la famille d'instance (J22) d'une chambre, d'une section, d'un cabinet.</summary>
    internal const string FamillesInstance = "InterconnexionJ22";

    /// <summary>L'audience supprimée connue du partenaire se note comme un code de liste : son ancien numéro.</summary>
    private const string ListeSupprimees = "AUDIENCE_CABINET_SUPPRIMEE";

    private const string UneFois = "SELECT 1 AS Id";

    private static string ListeV3(string liste, string table, string libelle, string autre = "NULL", string famille = "NULL")
        => $"SELECT N'{liste}' AS Liste, l.Code, CONVERT(nvarchar(400), l.{libelle}) AS Libelle, CONVERT(nvarchar(400), {autre}) AS Autre, {(famille == "NULL" ? "CONVERT(nvarchar(64), NULL)" : famille)} AS Famille FROM {table} AS l";

    private static string AvecFamille(string liste, string table) => ListeV3(liste, table, "LibelleEdition", "l.LibelleDeveloppe",
        $"(SELECT q.CodePartenaire FROM edi.EquivalenceCode AS q WHERE q.Partenaire = N'{FamillesInstance}' AND q.Liste = N'{table}' AND q.CodeGreffe = l.Code)");

    private static string ListeV2(string table, string prefixe, string libelle = "DEVELOPPE_EDIT", string famille = "NULL")
        => $"SELECT N'{table[3..]}', {prefixe}_VALEUR, CONVERT(nvarchar(400), {prefixe}_{libelle}), NULL, {famille} FROM {table}";

    private static string Personnes(string liste, string table, string id, string nom, string prenom)
        => $"SELECT N'{liste}', CONVERT(nvarchar(20), {id}), LEFT(CONCAT({nom}, '|', {prenom}), 400), CONVERT(nvarchar(400), {nom}), CONVERT(nvarchar(400), {prenom}) FROM {table}";

    /// <summary>Les codes que le partenaire n'a pas, ou plus sous ce libellé. Autre : le libellé développé d'une chambre, le nom d'une personne ; Famille : le code du partenaire, ou le prénom.</summary>
    private static readonly string LireListes = $"""
        SELECT x.* FROM (
            {string.Join("\n    UNION ALL ", AvecFamille("CHAMBRE", "pcol.Chambre"), AvecFamille("SECTION", "pcol.Section"), AvecFamille("CODE_CABINET", "pcol.Cabinet"), ListeV3("TYPE_AUD_CAB", "pcol.TypeAudience", "Libelle"),
                ListeV2("v2.CODE_ACTE_PROCE", "R_CODEACTEPR"), ListeV2("v2.NATURE_AFFAIRE", "R_NATUREAFFA", famille: "R_NATUREAFFA_INFOGREFFE_J29"), ListeV3("CATEGORIE_DEPOT", "rcs.CategorieDepot", "LibelleDeveloppe"),
                ListeV2("v2.TYPE_DECISION", "R_TYPEDECISI"), ListeV3("FORME_JURIDIQUE_UTI", "ref.FormeJuridique", "LibelleExhaustif"), ListeV2("v2.CODE_PLUMITIF", "R_CODEPLUMIT"), ListeV2("v2.TYPE_CLASSEMENT", "R_TYPECLASSE"),
                ListeV3("CALENDRIER", "ref.Calendrier", "LibelleDeveloppe"), Personnes("GREFFIER_ASSERMENTE", "ref.GreffierAssermente", "Id", "Nom", "Prenom"), Personnes("JUGE", "v2.JUGE", "JUG_ID_JUG", "JUG_NOM", "JUG_PRENOM"),
                Personnes("PARQUETIER", "v2.PARQUETIER", "PRQTR_ID_PRQTR", "PRQTR_NOM", "PRQTR_PRENOM"))}
        ) AS x
        WHERE NOT EXISTS (SELECT 1 FROM edi.EnvoiListe AS e WHERE e.Liste = x.Liste AND e.CodeGreffe = x.Code AND e.EstEnvoye = 1 AND ISNULL(e.Libelle, '') = ISNULL(x.Libelle, ''))
        ORDER BY x.Liste, LEN(x.Code), x.Code
        """;

    private const string MarquerListes = """
        SELECT j.Liste, j.Code, j.Libelle INTO #envoyes FROM OPENJSON(@codes) WITH (Liste nvarchar(128), Code nvarchar(20), Libelle nvarchar(400)) AS j;
        UPDATE e SET EstEnvoye = 1, EnvoyeLe = @le, Libelle = j.Libelle FROM edi.EnvoiListe AS e JOIN #envoyes AS j ON j.Liste = e.Liste AND j.Code = e.CodeGreffe;
        INSERT INTO edi.EnvoiListe (Liste, CodeGreffe, Libelle, EstEnvoye, EnvoyeLe)
        SELECT j.Liste, j.Code, j.Libelle, 1, @le FROM #envoyes AS j WHERE NOT EXISTS (SELECT 1 FROM edi.EnvoiListe AS e WHERE e.Liste = j.Liste AND e.CodeGreffe = j.Code);
        DROP TABLE #envoyes;
        """;

    internal static async Task<Extrait> ListesAsync(SqlConnection cn, string greffe, int id, DateTime maintenant, CancellationToken ct)
    {
        var lues = (await LireAsync(cn, LireListes, ct))[0].ToLookup(l => l.T("Liste"), StringComparer.Ordinal);
        var t = new Travail(greffe, maintenant);

        // Une ligne : son bloc, puis ses champs après le greffe et le code (null : pas dans le XML).
        void Ligne(string bloc, string code, params (string Champ, string? Valeur)[] champs)
        {
            var f = t.Ajouter(bloc, bloc.ToUpperInvariant(), code);
            foreach (var (champ, valeur) in champs) f[champ] = valeur;
        }
        void Simple(string bloc, string libelle, string liste)
        {
            foreach (var l in lues[liste]) Ligne(bloc, l.T("Code"), (libelle, l.T("Libelle")));
        }

        Ligne("j01", "VIDE", ("JTI_L", "Non renseigné par le greffe"), ("JTI_JFI_C", "DIV"));
        foreach (var l in lues["CHAMBRE"].Concat(lues["SECTION"]).Concat(lues["CODE_CABINET"]))
            Ligne("j01", l.T("Code"), ("JTI_L", l.T("Libelle")), ("JTI_JFI_C", l.T("Famille") is { Length: > 0 } famille ? famille : "DIV"));
        Simple("j02", "JTU_L", "TYPE_AUD_CAB");
        Simple("j03", "JMS_L", "CODE_ACTE_PROCE");
        foreach (var l in lues["NATURE_AFFAIRE"]) Ligne("j04", "NAT_" + l.T("Code"), ("JNA_L", l.T("Libelle")), ("JNA_FN_C", l.T("Famille") is { Length: > 0 } famille ? famille : null), ("JNA_DIFF_ON", "1"));
        foreach (var l in lues["CATEGORIE_DEPOT"]) Ligne("j04", "DEP_" + l.T("Code"), ("JNA_L", l.T("Libelle")), ("JNA_DIFF_ON", "0"));
        foreach (var (code, libelle, groupe) in new[]
                 { ("ENCOURS", "Affaire en cours", "ENCOURS"), ("TERMJUG", "Affaire terminée suite jugement", "TERMJUG"), ("TERMORDO", "Affaire terminée suite à ordonnance", "TERMJUG"), ("DEPOT", "Dépôt", "TERMJUG") })
            Ligne("j06", code, ("JPO_L", libelle), ("JPO_JEA_C", groupe));
        Simple("j07", "JRO_L", "TYPE_DECISION");
        Simple("j11", "FO_JU_L", "FORME_JURIDIQUE_UTI");
        Simple("j12", "JDN_L", "CODE_PLUMITIF");
        Ligne("j12", "CPVIDE", ("JDN_L", "Résultat non renseigné par le Greffe"));
        Simple("j12", "JDN_L", "TYPE_CLASSEMENT");
        Simple("j12", "JDN_L", "TYPE_DECISION");
        Ligne("j12", "DJVIDE", ("JDN_L", "Décision non renseigné par le Greffe"));
        foreach (var l in lues["CALENDRIER"]) Ligne("j12", l.T("Code"), ("JDN_L", l.T("Libelle")), ("JDN_FC_C", "CALENDRIER_PROC"), ("JDN_DIF_ON", "0"));
        Ligne("j12", "ENROLEMENT", ("JDN_L", "Enrôlement"));
        foreach (var (categorie, liste) in new[] { ('1', "GREFFIER_ASSERMENTE"), ('2', "JUGE"), ('3', "PARQUETIER") })
            foreach (var l in lues[liste]) Ligne("j24", categorie + l.T("Code").PadLeft(10, '0'), ("JPE_NOM", l.T("Autre")), ("JPE_PRENOM", l.T("Famille")));
        // R_CHAMBRE_INFOGREFFE_J32, le type de chambre, est vide au greffe 3801 et n'est pas importé : la balise part vide, comme chez RIG v2.
        foreach (var l in lues["CHAMBRE"]) Ligne("j33", l.T("Code"), ("JCT_L", l.T("Autre")), ("JCT_JTC_C", ""));

        var envoyes = JsonSerializer.Serialize(lues.SelectMany(l => l).Select(l => new { Liste = l.T("Liste"), Code = l.T("Code"), Libelle = l.T("Libelle") }));
        return new Extrait(id, Xml("XMLParametre", [new XElement("CodeGreffe", greffe)], t.Blocs), "", [new(MarquerListes, ("@codes", envoyes), ("@le", maintenant))], []);
    }

    /// <summary>EdiINTERJCTAudienceSupEdiSortant : les audiences retirées du rôle. Une ligne rangée naît « à envoyer », que l'audience ait été envoyée ou non.</summary>
    private const string SupprimeesAEnvoyer = $"""
        SELECT l.IdLigne AS Id FROM soc.LigneSupprimee AS l
        WHERE l.TableV3 = N'pcol.Audience' AND NOT EXISTS (SELECT 1 FROM edi.EnvoiListe AS e WHERE e.Liste = N'{ListeSupprimees}' AND e.CodeGreffe = CONVERT(nvarchar(20), l.IdLigne) AND e.EstEnvoye = 1)
        ORDER BY l.Id
        """;

    private const string LireSupprimee = """
        SELECT TOP (1) CONVERT(bit, CASE JSON_VALUE(Contenu, '$.EstAudience') WHEN 'true' THEN 1 ELSE 0 END) AS EstAudience, TRY_CONVERT(datetime2, JSON_VALUE(Contenu, '$.DateAudience')) AS DateAudience,
               JSON_VALUE(Contenu, '$.Chambre') AS Chambre, NULLIF(JSON_VALUE(Contenu, '$.Section'), '') AS Section, JSON_VALUE(Contenu, '$.Cabinet') AS Cabinet
        FROM soc.LigneSupprimee WHERE TableV3 = N'pcol.Audience' AND IdLigne = @id ORDER BY Id DESC
        """;

    internal static async Task<Extrait> AudienceSupprimeeAsync(SqlConnection cn, string greffe, int id, DateTime maintenant, CancellationToken ct)
    {
        var a = (await LireAsync(cn, LireSupprimee, ct, ("@id", id)))[0].Single();
        var (t, numero) = (new Travail(greffe, maintenant), id.ToString(CultureInfo.InvariantCulture));
        t.Ajouter("jau", "JAU-SUP", numero);
        var codes = JsonSerializer.Serialize(new[] { new { Liste = ListeSupprimees, Code = numero } });
        return new Extrait(id, Xml("XMLAudienceSup", [new XElement("CodeGreffe", greffe)], t.Blocs), ReferenceAudience(numero, a), [new(MarquerListes, ("@codes", codes), ("@le", maintenant))], []);
    }
}

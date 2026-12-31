using RigV3.Serveur.Import;

namespace RigV3.Bancs;

/// <summary>
/// CEUX QUI ENTOURENT UNE PROCEDURE, DANS UN JEU (lot 30 du plan-ed72ac5b, 30/12/2026) : chaque role d'Import.Organes se pose, se corrige et se relit sous ses noms de RIG v2, comme une procedure
/// (LiensDuJeu.Procedures.cs) : jeu.JugeV2 (JUG_*), jeu.ParquetierV2 (PRQTR_*), jeu.MandataireNommeV2 (MNDPC_*), jeu.JugeDesigneV2 (ETJCM_*), jeu.MandataireDesigneV2 (GRRPC_*),
/// jeu.DirigeantProcedureV2 (DRGPC_*), jeu.EntourageProcedureV2 (ERGPC_*), jeu.IntervenantProcedureV2 (INTRP_*), jeu.IntervenantHabituelV2 (INTRPR_*). En plus :
///   - une personne posee gagne son identite et sa personne, a un numero negatif ; la corriger corrige cette identite ;
///   - PLUSIEURS TABLES DE RIG v2 DANS UNE (le juge et le parquetier, les deux sortes d'organes nommes, les trois sortes d'acteurs) : le numero du jeu est garde ; s'il est deja pris par une ligne de l'autre sorte, la ligne prend
///     ce numero plus <see cref="Decalage"/>. Un parquetier est toujours decale : le code le nomme par son numero V2, que sa vue rend.
/// </summary>
internal static partial class LiensDuJeu
{
    private const int Decalage = 1_000_000;

    private static readonly string[] DuNom = ["Civilite", "Patronyme", "Prenom", "Prenoms", "NomUsage", "DateNaissance", "LieuNaissance", "DepartementNaissance", "ArrondissementNaissance", "PaysNaissance",
        "Nationalite", "Denomination", "ComplementDenomination", "Sigle", "Siren"];

    /// <summary>Les codes d'un role, vides dans RIG v2, NULL dans la V3 (la liste n'a pas de code vide).</summary>
    private static readonly string[] CodesDunRole = ["Civilite", "Statut", "Chambre", "Section", "QualificationProfession", "TypeMission", "Siren", "PaysNaissance", "Nationalite", "FonctionDirigeant", "RoleEntourage",
        "CodeGreffe"];

    /// <summary>Les codes du nom : leur liste les gagne, inactifs, comme ceux du role.</summary>
    private static readonly (string Colonne, string Liste)[] ListesDuNom = [("Civilite", "ref.Civilite"), ("PaysNaissance", "ref.Pays"), ("Nationalite", "ref.Nationalite")];

    /// <summary>La qualite d'un acteur, d'apres la table de RIG v2 qui le portait.</summary>
    private static string? Qualite(CarteTable t) => t == Organes.Dirigeant ? "Dirigeant" : t == Organes.Entourage ? "Entourage" : t == Organes.Intervenant ? "Intervenant" : null;

    // Une propriete : Vues (LiensDuJeu.cs) la lit pendant que la classe s'initialise.
    private static CarteTable[] DesProcedures => [.. Procedures.Tables, .. Organes.Roles, .. Instances.Tables];

    private static readonly Dictionary<string, string[]> SansSuite = new ReglesOrganes().Tables.Append(ReglesOrganes.Habituels).Where(t => t.Origine is not null)
        .GroupBy(t => t.Origine!.Table).ToDictionary(g => g.Key, g => g.SelectMany(t => t.Origine!.ColonnesEcartees).Select(c => c.V2).Distinct().ToArray());

    /// <summary>La table ou s'ecrit ce que la carte lit : la sienne, ou celle du role quand elle lit une vue.</summary>
    private static string Ecrite(CarteTable t) => t is Organes.Role r ? $"{r.Schema}.{r.Neuve}" : t.Cible;

    private static bool EstPersonne(CarteTable t) => t is Organes.Role && t.Colonnes.Any(c => c.V3 == "Civilite");

    /// <summary>La ligne ecrite <paramref name="d"/> que le jeu nomme <paramref name="numero"/>.</summary>
    private static string EstLaLigne(CarteTable t, string d, string numero) => t == Organes.Parquetier ? $"{d}.EstParquet = 1 AND ISNULL({d}.IdV2, {d}.Id) = {numero}" : $"{d}.{Cle(t)} = {numero}";

    /// <summary>Les colonnes de la table du role que la carte ne nomme pas : sa sorte, son identite, son numero V2.</summary>
    private static (string V3, string Valeur)[] EnPlus(CarteTable t) => t is not Organes.Role r ? [] :
    [
        ("IdV2", $"i.{t.CleV2}"),
        .. EstPersonne(t) ? [("IdIdentite", "CAST(NULL AS int)")] : Array.Empty<(string, string)>(),
        .. r.Neuve == "MandataireJudiciaire" ? [] : new[] { ("TableV2", $"CASE WHEN i.{t.CleV2} IS NOT NULL THEN N'{t.V2}' END") },
        .. r.Neuve == "Magistrat" ? [("EstParquet", $"CAST({(t == Organes.Parquetier ? 1 : 0)} AS bit)")] : Array.Empty<(string, string)>(),
        .. Qualite(t) is { } q ? [("Qualite", $"N'{q}'")] : Array.Empty<(string, string)>(),
        .. t == Organes.IntervenantHabituel ? [("Usage", "N'Intervenant'")] : Array.Empty<(string, string)>(),
        .. t == Organes.Parquetier ? [("Id", $"i.{t.CleV2} + {Decalage}")] : Array.Empty<(string, string)>(),
    ];

    /// <summary>Avant de poser les lignes d'un role (#l) : leur numero, et le nom de qui le tient.</summary>
    private static string Preparer(CarteTable t)
    {
        if (t.V2 == "INSTANCE") return AffairesNommees;
        if (t is not Organes.Role r) return "";
        var (l, table) = ($"#l{t.V3}", Ecrite(t));
        var autre = r.Neuve == "OrganeProcedure" ? (t == Organes.JugeNomme ? "t.IdMandataireJudiciaire IS NOT NULL" : "t.IdMagistrat IS NOT NULL") : Qualite(t) is { } q ? $"t.Qualite <> N'{q}'" : null;
        var numero = autre is null ? "" : $"UPDATE l SET Id = l.Id + {Decalage} FROM {l} AS l WHERE EXISTS (SELECT 1 FROM {table} AS t WHERE t.Id = l.Id AND {autre});";
        if (!EstPersonne(t)) return numero;
        var noms = t.Colonnes.Where(c => DuNom.Contains(c.V3)).Select(c => (Lue: c.V3, Colonne: c.V3 == "Siren" ? "SirenDeclare" : c.V3)).ToArray();
        var codes = string.Join(" ", ListesDuNom.Where(c => noms.Any(n => n.Colonne == c.Colonne)).Select(c =>
            $"INSERT INTO {c.Liste} (Code, EstActif) SELECT DISTINCT l.{c.Colonne}, 0 FROM {l} AS l WHERE l.{c.Colonne} IS NOT NULL AND NOT EXISTS (SELECT 1 FROM {c.Liste} AS c WHERE c.Code = l.{c.Colonne});"));
        return $"""
            {numero}
            UPDATE l SET IdIdentite = t.IdIdentite FROM {l} AS l JOIN {table} AS t ON t.Id = l.Id;
            {codes}
            UPDATE i SET {string.Join(", ", noms.Select(c => $"{c.Colonne} = l.{c.Lue}"))} FROM rcs.Identite AS i JOIN {l} AS l ON l.IdIdentite = i.Id;
            DECLARE @q int = (SELECT MIN(v.Id) FROM (SELECT MIN(Id) AS Id FROM rcs.Personne UNION ALL SELECT MIN(Id) FROM rcs.Identite UNION ALL SELECT -1000000) AS v), @avant int;
            SET @avant = @q;
            UPDATE {l} SET @q = IdIdentite = @q - 1 WHERE IdIdentite IS NULL;
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature, EstEntreprise) SELECT IdIdentite, N'{(t.Colonnes.Any(c => c.V3 == "Patronyme") ? "Physique" : "Morale")}', 0 FROM {l} WHERE IdIdentite < @avant;
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, {string.Join(", ", noms.Select(c => c.Colonne))}) SELECT IdIdentite, IdIdentite, 1, {string.Join(", ", noms.Select(c => c.Lue))} FROM {l} WHERE IdIdentite < @avant;
            SET IDENTITY_INSERT rcs.Identite OFF;
            """;
    }
}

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
        "Nationalite", "Denomination", "ComplementDenomination", "FormeJuridique", "Sigle", "Siren"];

    /// <summary>Les codes d'un role, vides dans RIG v2, NULL dans la V3 (la liste n'a pas de code vide).</summary>
    private static readonly string[] CodesDunRole = ["Civilite", "Statut", "Chambre", "Section", "QualificationProfession", "TypeMission", "Siren", "PaysNaissance", "Nationalite", "FonctionDirigeant", "RoleEntourage",
        "CodeGreffe", "FormeJuridique", "ModePresentation", "ModeDelivrance", "TypeParticipant", "EtatCreance"];

    /// <summary>Les codes du nom : leur liste les gagne, inactifs, comme ceux du role.</summary>
    private static readonly (string Colonne, string Liste)[] ListesDuNom = [("Civilite", "ref.Civilite"), ("PaysNaissance", "ref.Pays"), ("Nationalite", "ref.Nationalite"), ("FormeJuridique", "ref.FormeJuridique")];

    /// <summary>La qualite d'un acteur, d'apres la table de RIG v2 qui le portait.</summary>
    private static string? Qualite(CarteTable t) => t == Organes.Dirigeant ? "Dirigeant" : t == Organes.Entourage ? "Entourage" : t == Organes.Intervenant ? "Intervenant" : null;

    // Une propriete : Vues (LiensDuJeu.cs) la lit pendant que la classe s'initialise.
    private static CarteTable[] DesProcedures => [.. Procedures.Tables, .. Organes.Roles, .. Instances.Tables, .. PartiesInstance.Roles,
        .. Preventions.Tables, Creance, Preventions.Expert, Preventions.Participant, Banques.DesExpertises, CourriersJudiciaires.Modele,
        Partenaires.NatureDocument, Partenaires.Kbis, Partenaires.Liasse, Partenaires.Destinataire, Partenaires.Avis, Partenaires.Siren, Partenaires.TribunalDigital, .. Registre.Tables.Where(t => t.V2 is "CFE" or "TYPE_LIASSE_CFE"), .. LesAnnonces];

    // ------------------------------------------------------------------------------------------------ Une creance (jeu.CreanceNommeeV2, CRNPC_*) et son creancier (jeu.CreancierV2, CREPC_*)

    /// <summary>RIG v2 a deux tables, la V3 une ligne : la creance porte son creancier (lot 22, 31/12/2026).</summary>
    private static Organes.Role Creance => Preventions.Creance with { Colonnes = [.. Preventions.Creance.Colonnes, ("CREPC_CIVILITE", "Civilite"), ("CREPC_NOM", "Denomination"), ("CREPC_SIREN", "Siren"),
        ("CREPC_ID_ADRBS", "IdAdresse"), ("CREPC_ID_MNDTR", "IdMandataire"), ("CREPC_MODE_PRESENTATION", "ModePresentation"), ("CREPC_REFERENCES", "ReferencesCreancier"), ("CREPC_REFERENCES_MAND", "ReferencesMandataire")] };

    /// <summary>Un jeu pose le creancier d'abord : il attend dans jeu.CreancierPose la creance qui le nomme (CRNPC_ID_CREPC). Il se relit ensuite sur elle, au numero de la creance.</summary>
    private static readonly string[] LesCreanciers =
    [
        """
        IF OBJECT_ID(N'jeu.CreancierPose') IS NULL
            CREATE TABLE jeu.CreancierPose (CREPC_ID_CREPC int NOT NULL PRIMARY KEY, CREPC_SUBROGE bit NULL, CREPC_CIVILITE nvarchar(7) NULL, CREPC_NOM nvarchar(512) NULL, CREPC_SIREN nvarchar(9) NULL, CREPC_ID_ADRBS int NULL,
                CREPC_ID_MNDTR int NULL, CREPC_MODE_PRESENTATION nvarchar(5) NULL, CREPC_REFERENCES nvarchar(32) NULL, CREPC_REFERENCES_MAND nvarchar(32) NULL);
        IF OBJECT_ID(N'pcol.CreanceNommee') IS NOT NULL AND OBJECT_ID(N'jeu.CreancierV2') IS NULL
            EXEC (N'CREATE VIEW jeu.CreancierV2 AS SELECT f.Id + 0 AS CREPC_ID_CREPC, CAST(0 AS bit) AS CREPC_SUBROGE, f.Civilite AS CREPC_CIVILITE, f.Denomination AS CREPC_NOM, f.Siren AS CREPC_SIREN, f.IdAdresse AS CREPC_ID_ADRBS,
                f.IdMandataire AS CREPC_ID_MNDTR, f.ModePresentation AS CREPC_MODE_PRESENTATION, f.ReferencesCreancier AS CREPC_REFERENCES, f.ReferencesMandataire AS CREPC_REFERENCES_MAND
                FROM (SELECT 1 AS u) AS u LEFT JOIN pcol.CreanceNommee AS f ON 1 = 1 WHERE f.Id IS NOT NULL');
        """,
        Declencheur("PoserCreancierV2", "CreancierV2", "INSERT", "DELETE a FROM jeu.CreancierPose AS a JOIN inserted AS i ON i.CREPC_ID_CREPC = a.CREPC_ID_CREPC; INSERT INTO jeu.CreancierPose SELECT i.* FROM inserted AS i;"),
    ];

    /// <summary>L'usage d'une ligne du repertoire, que les parties, les creanciers et les intervenants partagent.</summary>
    private static string? Usage(CarteTable t) => t == Organes.IntervenantHabituel ? "Intervenant" : t == PartiesInstance.Habituelle ? "Partie" : null;

    // ------------------------------------------------------------------------------------------------ Une partie (jeu.PartieNommeeV2, PRT_*), ses avocats, son entreprise

    private static string SonDossier(string i) => $"ISNULL({i}.PRT_ID_DSRCS, (SELECT n.Id FROM rcs.Dossier AS n WHERE n.NumeroNonInscrit = {i}.PRT_ID_NINSC))";
    private static string SaPersonne(string i) => $"COALESCE((SELECT e.IdPersonne FROM rcs.Identite AS e WHERE e.Id = {i}.PRT_ID_RPRTR), (SELECT r.IdPersonne FROM rcs.PartieHabituelle AS r WHERE r.Id = {i}.PRT_ID_PRTRP))";

    /// <summary>Ce qu'une ligne de PARTIE dit hors de sa table : corrige a part.</summary>
    private static readonly string[] AutrePart = ["IdEntreprise", "IdDossierRcs", "NumeroNonInscrit", "IdPostulant", "PresencePostulant", "IdPlaidant", "PresencePlaidant"];

    /// <summary>Les avocats des parties de #avocats, a la place de ceux qu'elles avaient.</summary>
    private const string PoserAvocats = """
        DELETE r FROM pcol.Representation AS r JOIN #avocats AS l ON l.Id = r.IdPartie;
        INSERT INTO pcol.Representation (IdPartie, Qualite, IdMandataire, PresenceJugement)
        SELECT l.Id, v.Qualite, v.IdMandataire, ISNULL(NULLIF(v.Presence, ''), 'D') FROM #avocats AS l
        CROSS APPLY (VALUES (N'Postulant', l.IdPostulant, l.PresencePostulant), (N'Plaidant', l.IdPlaidant, l.PresencePlaidant)) AS v (Qualite, IdMandataire, Presence) WHERE v.IdMandataire > 0;
        """;

    private const string CorrigerPartie = """
        IF UPDATE(PRT_ID_DSRCS) OR UPDATE(PRT_ID_NINSC) UPDATE d SET IdDossier = @dossier FROM pcol.Partie AS d JOIN inserted AS i ON i.PRT_ID_PRT = d.Id;
        IF UPDATE(PRT_ID_RPRTR)
        BEGIN
            IF EXISTS (SELECT 1 FROM inserted AS i JOIN deleted AS a ON a.PRT_ID_PRT = i.PRT_ID_PRT WHERE i.PRT_ID_RPRTR IS NULL AND a.PRT_ID_RPRTR IS NOT NULL) THROW 51000, N'jeu.PartieNommeeV2 : une partie ne quitte pas son entreprise ; la retirer et la reposer', 1;
            UPDATE n SET IdPersonne = e.IdPersonne, EstCourante = 0 FROM rcs.Identite AS n JOIN pcol.Partie AS d ON d.IdIdentite = n.Id JOIN inserted AS i ON i.PRT_ID_PRT = d.Id JOIN rcs.Identite AS e ON e.Id = i.PRT_ID_RPRTR WHERE n.IdPersonne <> e.IdPersonne;
        END;
        IF UPDATE(PRT_ID_MNDTR_POS) OR UPDATE(PRT_ID_MNDTR_PLAI) OR UPDATE(PRT_MANDATAIRE_EDITION_JUGEMENT) OR UPDATE(PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT)
        BEGIN
            SELECT PRT_ID_PRT AS Id, PRT_ID_MNDTR_POS AS IdPostulant, PRT_MANDATAIRE_EDITION_JUGEMENT AS PresencePostulant, PRT_ID_MNDTR_PLAI AS IdPlaidant, PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT AS PresencePlaidant INTO #avocats FROM inserted;
            @avocats
        END;
        """;

    private static readonly Dictionary<string, string[]> SansSuite = new ReglesOrganes().Tables.Concat(new ReglesPreventions().Tables).Append(ReglesOrganes.Habituels).Concat(new ReglesParties().Tables).Concat(new ReglesPersonnesParties().Tables.Where(t => t.Cible == "rcs.Repertoire")).Where(t => t.Origine is not null)
        .GroupBy(t => t.Origine!.Table).ToDictionary(g => g.Key, g => g.SelectMany(t => t.Origine!.ColonnesEcartees).Select(c => c.V2).Distinct()
            .Except(PartiesInstance.Roles.Concat(Preventions.Roles).Where(r => r.V2 == g.Key).SelectMany(r => r.Colonnes.Select(c => c.V2).Concat(r.Rendues.Keys))).ToArray());

    /// <summary>La table ou s'ecrit ce que la carte lit : la sienne, ou celle du role quand elle lit une vue.</summary>
    private static string Ecrite(CarteTable t) => t is Organes.Role r ? $"{r.Schema}.{r.Neuve}" : t.Cible;

    private static bool EstPersonne(CarteTable t) => t is Organes.Role && t.Colonnes.Any(c => c.V3 == "Civilite");

    /// <summary>La ligne ecrite <paramref name="d"/> que le jeu nomme <paramref name="numero"/>.</summary>
    private static string EstLaLigne(CarteTable t, string d, string numero) => LaLigneDeLAnnonce(t, d, numero) is { } annonce ? annonce : t == Organes.Parquetier ? $"{d}.EstParquet = 1 AND ISNULL({d}.IdV2, {d}.Id) = {numero}" : $"{d}.{Cle(t)} = {numero}";

    /// <summary>Les colonnes de la table du role que la carte ne nomme pas : sa sorte, son identite, son numero V2.</summary>
    private static (string V3, string Valeur)[] EnPlus(CarteTable t) => EstAnnonce(t) ? EnPlusDeLAnnonce(t) : t == Banques.DesExpertises ? [("Id", $"i.{t.CleV2}"), ("IdV2", $"i.{t.CleV2}"), ("TableV2", $"N'{t.V2}'"), ("Usage", "N'Expertise'")] : t is not Organes.Role r ? [] :
    [
        ("IdV2", $"i.{t.CleV2}"),
        .. EstPersonne(t) ? [("IdIdentite", "CAST(NULL AS int)")] : Array.Empty<(string, string)>(),
        .. r.Neuve is "MandataireJudiciaire" or "Creance" or "Expert" or "ParticipantMesure" ? [] : new[] { ("TableV2", $"CASE WHEN i.{t.CleV2} IS NOT NULL THEN N'{t.V2}' END") },
        .. r.Neuve == "Magistrat" ? [("EstParquet", $"CAST({(t == Organes.Parquetier ? 1 : 0)} AS bit)")] : Array.Empty<(string, string)>(),
        .. Qualite(t) is { } q ? [("Qualite", $"N'{q}'")] : Array.Empty<(string, string)>(),
        .. Usage(t) is { } u ? [("Usage", $"N'{u}'")] : Array.Empty<(string, string)>(),
        .. t == PartiesInstance.Partie ? [("IdDossier", SonDossier("i")), ("IdPersonne", SaPersonne("i"))] : Array.Empty<(string, string)>(),
        .. t == Organes.Parquetier ? [("Id", $"i.{t.CleV2} + {Decalage}")] : Array.Empty<(string, string)>(),
    ];

    /// <summary>Avant de poser les lignes d'un role (#l) : leur numero, et le nom de qui le tient.</summary>
    private static string Preparer(CarteTable t)
    {
        if (t.V2 == "INSTANCE") return AffairesNommees;
        if (t is not Organes.Role r) return "";
        var (l, table) = ($"#l{t.V3}", Ecrite(t));
        var autre = r.Neuve == "OrganeProcedure" ? (t == Organes.JugeNomme ? "t.IdMandataireJudiciaire IS NOT NULL" : "t.IdMagistrat IS NOT NULL") : Qualite(t) is { } q ? $"t.Qualite <> N'{q}'" : Usage(t) is { } u ? $"t.Usage <> N'{u}'" : null;
        var numero = autre is null ? "" : $"UPDATE l SET Id = l.Id + {Decalage} FROM {l} AS l WHERE EXISTS (SELECT 1 FROM {table} AS t WHERE t.Id = l.Id AND {autre});";
        if (!EstPersonne(t)) return numero;
        var noms = t.Colonnes.Where(c => DuNom.Contains(c.V3)).Select(c => (Lue: c.V3, Colonne: c.V3 == "Siren" ? "SirenDeclare" : c.V3)).ToArray();
        var codes = string.Join(" ", ListesDuNom.Where(c => noms.Any(n => n.Colonne == c.Colonne)).Select(c =>
            $"INSERT INTO {c.Liste} (Code, EstActif) SELECT DISTINCT l.{c.Colonne}, 0 FROM {l} AS l WHERE l.{c.Colonne} IS NOT NULL AND NOT EXISTS (SELECT 1 FROM {c.Liste} AS c WHERE c.Code = l.{c.Colonne});"));
        // Une partie rejoint l'entreprise qu'elle nomme, sinon la partie habituelle dont elle vient, comme a l'import : elle y ajoute son nom, qui n'est pas le nom courant.
        var (personne, seule, reunie) = t == PartiesInstance.Partie ? ("ISNULL(IdPersonne, IdIdentite)", " AND IdPersonne IS NULL", ", IdPersonne = ISNULL(l.IdPersonne, i.IdPersonne)") : ("IdIdentite", "", "");
        // Une ligne sans nom n'existe que reprise de RIG v2 (CK_Identite_Nommee) : elle dit sa table, comme a l'import.
        var dits = noms.Where(c => c.Colonne is "Denomination" or "Patronyme").Select(c => $"{c.Lue} IS NULL").ToArray();
        var origine = dits.Length == 0 ? "NULL" : $"CASE WHEN {string.Join(" AND ", dits)} THEN N'{t.V2}' END";
        var nature = PartiesInstance.Roles.Contains(t) || t.V2 is "CREANCE_PC" or "EXPERT" or "PARTICIPANT" ? "CASE WHEN Civilite IN ('MR', 'MME', 'MLLE', 'ME') THEN N'Physique' ELSE N'Morale' END" : t.Colonnes.Any(c => c.V3 == "Patronyme") ? "N'Physique'" : "N'Morale'";
        return $"""
            {(t == PartiesInstance.Partie ? "SELECT * INTO #avocats FROM #lPartieNommee;" : "")}
            {numero}
            UPDATE l SET IdIdentite = t.IdIdentite FROM {l} AS l JOIN {table} AS t ON t.Id = l.Id;
            {codes}
            UPDATE i SET {string.Join(", ", noms.Select(c => $"{c.Colonne} = l.{c.Lue}"))}{reunie} FROM rcs.Identite AS i JOIN {l} AS l ON l.IdIdentite = i.Id;
            DECLARE @q int = (SELECT MIN(v.Id) FROM (SELECT MIN(Id) AS Id FROM rcs.Personne UNION ALL SELECT MIN(Id) FROM rcs.Identite UNION ALL SELECT -1000000) AS v), @avant int;
            SET @avant = @q;
            UPDATE {l} SET @q = IdIdentite = @q - 1 WHERE IdIdentite IS NULL;
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature, EstEntreprise) SELECT IdIdentite, {nature}, 0 FROM {l} WHERE IdIdentite < @avant{seule};
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, TableV2, {string.Join(", ", noms.Select(c => c.Colonne))}) SELECT IdIdentite, {personne}, IIF(IdIdentite = {personne}, 1, 0), {origine}, {string.Join(", ", noms.Select(c => c.Lue))} FROM {l} WHERE IdIdentite < @avant;
            SET IDENTITY_INSERT rcs.Identite OFF;
            """;
    }
}

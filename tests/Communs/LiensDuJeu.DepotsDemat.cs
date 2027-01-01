using RigV3.Serveur.Import;

namespace RigV3.Bancs;

/// <summary>
/// LES DEPOTS DEMATERIALISES DANS UN JEU (lot 33 du plan-ed72ac5b, 01/01/2027 ; EDI-060), sous les noms de RIG v2, a lire comme a ecrire : une vue par table reunie dans edi.DepotDemat, edi.EchangeDepot
/// ou edi.PieceDepot, tiree de la carte de l'import (<see cref="DepotsDemat"/>). Le declencheur repartit la ligne entre le tronc, la table propre a sa nature et ses contenus.
/// Deux tables V2 numerotaient chacune leurs depots : le numero du jeu est celui de la table neuve s'il y est libre, sinon elle en donne un autre ; la vue montre toujours celui du jeu (NumeroDossier), et un
/// lien se dit par lui. Un type de piece, de depot ou un motif absent de sa liste y entre, inactif.
/// </summary>
internal static partial class LiensDuJeu
{
    private static (string V2, string Vue)[] LesDepots =>
    [
        .. DepotsDemat.Depots.Select(d => ($"v2.{d.V2}", $"jeu.{VueDuDepot(d)}")), .. DesPieces.Select(p => ($"v2.{p.Table.V2}", $"jeu.{p.Vue}")), .. AutourDesDepots.Select(t => ($"v2.{t.V2}", $"jeu.{t.V3}V2")),
    ];

    private static readonly string[] TablesDesDepots =
        ["edi.DepotDemat", "edi.DepotComptes", "edi.DemandeRenvoi", "edi.MiseAJourAvocat", "edi.StructureAvocat", "edi.EchangeDepot", "edi.PieceDepot", "edi.ControlePiece", "edi.TarifDepot", "edi.PaiementDepot"];

    private static string VueDuDepot(DepotsDemat.Depot d) => d == DepotsDemat.DesRetours ? "RetourAudienceV2" : d == DepotsDemat.DesSuitesDeRenvoi ? "SuiteRenvoiV2" : d.V3 + "V2";

    private static (string Vue, Recommandes.Table Table, string[] Natures)[] DesPieces =>
    [
        ("PieceDepotV2", DepotsDemat.Piece, [DepotsDemat.Liasse, DepotsDemat.Actes, DepotsDemat.Surete]), ("PieceMandataireV2", DepotsDemat.PieceDuMandataire, [DepotsDemat.Mandataire]),
        ("FichierNotificationV2", DepotsDemat.FichierNotification, [DepotsDemat.Notification]), ("FichierReponseV2", DepotsDemat.FichierReponse, [DepotsDemat.ReponseNotification]),
    ];

    private static Recommandes.Table[] AutourDesDepots =>
    [
        DepotsDemat.Controle, DepotsDemat.Tarif, DepotsDemat.PaiementAnnonce, DepotsDemat.StructureDAvocat, DepotsDemat.Emetteur, DepotsDemat.TypePiece, DepotsDemat.TypeDepotMandataire, DepotsDemat.MotifRenvoi,
    ];

    /// <summary>Le depot qu'une ligne nomme, et sous quelle nature. Une piece ou un message de formalite en a trois possibles, chacun dans sa colonne.</summary>
    private static (string Colonne, string Nature)[] DepotsNommes(CarteTable t)
    {
        var p = t.CleV2[..(t.CleV2.IndexOf('_') + 1)];
        if (t == DepotsDemat.Piece || t == DepotsDemat.DesFormalites) return [(p + "ID_DMTLCF", DepotsDemat.Liasse), (p + "ID_DMTDAS", DepotsDemat.Actes), (p + "ID_DMTRSM", DepotsDemat.Surete)];
        var colonne = t.Colonnes.FirstOrDefault(c => c.V3 == "IdDepotDemat").V2;
        return colonne is null ? [] : [(colonne, DepotsDemat.Depots.First(d => d.V2 == t.Visees["IdDepotDemat"]).Nature)];
    }

    private static string NumeroDuDepot(string nature) => $"(SELECT d.NumeroDossier FROM edi.DepotDemat AS d WHERE d.Id = f.IdDepotDemat AND d.Nature = N'{nature}')";

    private static string LeDepotNomme((string Colonne, string Nature)[] depots) =>
        $"COALESCE({string.Join(", ", depots.Select(d => $"(SELECT MIN(d.Id) FROM edi.DepotDemat AS d WHERE d.Nature = N'{d.Nature}' AND d.NumeroDossier = i.{d.Colonne})").Concat(depots.Select(d => "i." + d.Colonne)))}, NULL)";

    private static bool EstUneDate(string v3) => v3.StartsWith("Date", StringComparison.Ordinal) || v3.EndsWith("Le", StringComparison.Ordinal);

    private static bool EstUnCompte(string v3) => v3.StartsWith("IdCompte", StringComparison.Ordinal);

    private static bool ToujoursDit(string v3) => v3 is "EstResultatConfidentiel" or "EstPresentationSimplifiee" or "EstDispenseAnnexe" or "EstPurge" or "EstSupprimee" or "EstDateObligatoire" or "EstDemat"
        || v3.StartsWith("Envoie", StringComparison.Ordinal) || v3.StartsWith("Recoit", StringComparison.Ordinal);

    private static string Lue((string V2, string V3) c) => c.V3 switch
    {
        _ when EstUneDate(c.V3) => $"CAST(f.{c.V3} AS datetime)",
        _ when EstUnCompte(c.V3) => $"(SELECT MIN(k.IdV2) FROM soc.Compte AS k WHERE k.Id = f.{c.V3})",
        "IdPieceDepot" => "(SELECT ISNULL(x.IdV2, x.Id) FROM edi.PieceDepot AS x WHERE x.Id = f.IdPieceDepot)",
        _ when c.V2 == "WDMND_ID_WEB" => $"TRY_CONVERT(int, f.{c.V3})",
        _ => $"f.{c.V3}",
    };

    private static string EcriteDepuis((string V2, string V3) c) => c.V3 switch
    {
        _ when EstUneDate(c.V3) => $"i.{c.V2}",
        _ when EstUnCompte(c.V3) => $"(SELECT MIN(k.Id) FROM soc.Compte AS k WHERE k.IdV2 = i.{c.V2})",
        "IdPieceDepot" => $"ISNULL((SELECT MIN(x.Id) FROM edi.PieceDepot AS x WHERE x.TableV2 = N'DEMAT_CREFO_PJ' AND x.IdV2 = i.{c.V2}), i.{c.V2})",
        "EstActif" or "EstVisualisable" => $"ISNULL(i.{c.V2}, 1)",
        _ when ToujoursDit(c.V3) => $"ISNULL(i.{c.V2}, 0)",
        _ when c.V3.StartsWith("Id", StringComparison.Ordinal) || c.V3.StartsWith("Est", StringComparison.Ordinal) || c.V3.StartsWith("Montant", StringComparison.Ordinal) => $"i.{c.V2}",
        // Un texte libre garde ses blancs de fin, comme a l'import : la reponse au portail le porte tel quel.
        _ when c.V3.StartsWith("Motif", StringComparison.Ordinal) => $"NULLIF(i.{c.V2}, N'')",
        _ => $"NULLIF(RTRIM(i.{c.V2}), N'')",
    };

    private static string Creer(string table, string vue, string colonnes, string source) =>
        $"IF OBJECT_ID(N'{table}') IS NOT NULL AND OBJECT_ID(N'jeu.{vue}') IS NULL EXEC (N'{Echappe($"CREATE VIEW jeu.{vue} AS SELECT {colonnes} FROM (SELECT 1 AS u) AS u LEFT JOIN {source}")}');";

    /// <summary>Les codes que ces lignes disent et que leur liste n'a pas.</summary>
    private static string CodesDeListe(IEnumerable<(string V2, string V3)> colonnes) => string.Concat(
        from c in colonnes
        join l in new[] { ("TypePiece", "TypePieceDepot"), ("TypeDepot", "TypeDepotMandataire") } on c.V3 equals l.Item1
        select $"INSERT INTO edi.{l.Item2} (Code, Libelle, EstActif) SELECT DISTINCT RTRIM(i.{c.V2}), RTRIM(i.{c.V2}), 0 FROM inserted AS i WHERE i.{c.V2} <> '' AND NOT EXISTS (SELECT 1 FROM edi.{l.Item2} AS x WHERE x.Code = RTRIM(i.{c.V2})); ");

    private static IEnumerable<string> DepotsSousNomsV2() =>
    [
        .. DepotsDemat.Depots.SelectMany(d => UneVue(VueDuDepot(d), d.Table, d, $"f.Nature = N'{d.Nature}'", [("Nature", $"N'{d.Nature}'"), ("TableV2", $"N'{d.V2}'")], d.Tronc, d)),
        .. DesPieces.SelectMany(p => UneVue(p.Vue, "edi.PieceDepot", p.Table, $"EXISTS (SELECT 1 FROM edi.DepotDemat AS n WHERE n.Id = f.IdDepotDemat AND n.Nature IN ({string.Join(", ", p.Natures.Select(n => $"N'{n}'"))}))",
            [("TableV2", $"N'{p.Table.V2}'")], p.Table.Colonnes)),
        .. AutourDesDepots.SelectMany(t => t.EstListe ? UneListe(t) : UneVue(t.V3 + "V2", t.Cible, t, "1 = 1", [], t.Colonnes)),
    ];

    /// <summary>La vue d'une table a numero, et ses trois declencheurs. <paramref name="depot"/> : elle a aussi des contenus, et parfois une table propre.</summary>
    private static IEnumerable<string> UneVue(string vue, string table, CarteTable t, string filtre, (string V3, string Valeur)[] constantes, (string V2, string V3)[] tronc, DepotsDemat.Depot? depot = null)
    {
        const string numero = "ISNULL(f.IdV2, f.Id)";
        var cle = t.CleV2;
        var depots = DepotsNommes(t);
        var directes = tronc.Where(c => c.V3 is not ("Id" or "IdDepotDemat")).ToArray();
        var ecrites = directes.Select(c => (c.V3, Valeur: EcriteDepuis(c))).Concat(depots.Length == 0 ? [] : [("IdDepotDemat", LeDepotNomme(depots))]).ToArray();
        var (propres, contenus) = (depot?.Propres ?? [], depot?.Contenus ?? []);
        var lues = new[] { $"{numero} + 0 AS {cle}" }
            .Concat(directes.Select(c => $"{Lue(c)} AS {c.V2}")).Concat(depots.Select(d => $"{NumeroDuDepot(d.Nature)} AS {d.Colonne}"))
            .Concat(propres.Select(c => $"{Lue(c).Replace("f.", "p.", StringComparison.Ordinal)} AS {c.V2}"))
            .Concat(contenus.Select(c => $"(SELECT c.{(c.V3 == DepotsDemat.Flux ? "Binaire" : "Texte")} FROM edi.DepotContenu AS c WHERE c.{depot!.LienTronc} = f.Id AND c.Nature = N'{c.V3}') AS {c.V2}"))
            .Concat(t.Ecartees.Select(e => e.V2).Where(c => depots.All(d => d.Colonne != c)).Select(c => $"CAST(NULL AS {(c.Contains("DATE", StringComparison.Ordinal) ? "datetime" : c.Contains("_ID_", StringComparison.Ordinal) ? "int" : "varchar(200)")}) AS {c}"));
        yield return Creer(table, vue, string.Join(", ", lues), $"{table} AS f ON 1 = 1{(depot?.Propre is { } propre ? $" LEFT JOIN {propre} AS p ON p.IdDepotDemat = f.Id" : "")} WHERE f.Id IS NOT NULL AND {filtre}");

        // Une ligne sans numero prend le suivant, comme la cle automatique de RIG v2.
        // Une ligne posee ou corrigee (l : sa ligne neuve, i : ce que dit le jeu).
        string Autour(string lignes, string dit = "inserted") => (depot?.Propre is not { } sienne ? "" : $"""
            UPDATE p SET {string.Join(", ", propres.Select(c => $"{c.V3} = {EcriteDepuis(c)}"))} FROM {sienne} AS p JOIN {lignes} AS l ON l.Id = p.IdDepotDemat JOIN {dit} AS i ON i.{cle} = l.Numero;
            INSERT INTO {sienne} (IdDepotDemat, {string.Join(", ", propres.Select(c => c.V3))}) SELECT l.Id, {string.Join(", ", propres.Select(EcriteDepuis))} FROM {lignes} AS l JOIN {dit} AS i ON i.{cle} = l.Numero
            WHERE NOT EXISTS (SELECT 1 FROM {sienne} AS x WHERE x.IdDepotDemat = l.Id);
            """) + string.Concat(contenus.Select(c =>
            {
                var colonne = c.V3 == DepotsDemat.Flux ? "Binaire" : "Texte";
                return $"""

                    DELETE c FROM edi.DepotContenu AS c JOIN {lignes} AS l ON l.Id = c.{depot!.LienTronc} WHERE c.Nature = N'{c.V3}';
                    INSERT INTO edi.DepotContenu ({depot.LienTronc}, Nature, {colonne}) SELECT l.Id, N'{c.V3}', i.{c.V2} FROM {lignes} AS l JOIN {dit} AS i ON i.{cle} = l.Numero WHERE i.{c.V2} IS NOT NULL;
                    """;
            }));
        yield return Declencheur("Poser" + vue, vue, "INSERT", $"""
            IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;
            SELECT * INTO #i{vue} FROM inserted;
            DECLARE @d{vue} int = (SELECT MAX(n) FROM (SELECT ISNULL(MAX(f.IdV2), 0) AS n FROM {table} AS f WHERE {filtre} UNION ALL SELECT ISNULL(MAX({cle}), 0) FROM #i{vue}) AS x);
            WITH sans AS (SELECT {cle}, ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS rang FROM #i{vue} WHERE {cle} IS NULL) UPDATE sans SET {cle} = @d{vue} + rang;
            {CodesDeListe(directes)}
            DECLARE @l{vue} TABLE (Id int, Numero int PRIMARY KEY);
            DECLARE @n int = (SELECT ISNULL(MAX(Id), 5000000) FROM {table} WHERE Id BETWEEN 5000000 AND 9999999);
            INSERT INTO @l{vue} SELECT CASE WHEN EXISTS (SELECT 1 FROM {table} AS x WHERE x.Id = i.{cle}) THEN @n + ROW_NUMBER() OVER (ORDER BY i.{cle}) ELSE i.{cle} END, i.{cle} FROM #i{vue} AS i;
            SET IDENTITY_INSERT {table} ON;
            INSERT INTO {table} (Id, IdV2, {string.Join(", ", constantes.Concat(ecrites).Select(c => c.V3))}) SELECT l.Id, l.Numero, {string.Join(", ", constantes.Concat(ecrites).Select(c => c.Valeur))}
            FROM #i{vue} AS i JOIN @l{vue} AS l ON l.Numero = i.{cle};
            SET IDENTITY_INSERT {table} OFF;
            {Autour("@l" + vue, "#i" + vue)}
            """);
        yield return Declencheur("Corriger" + vue, vue, "UPDATE", $"""
            IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;
            {CodesDeListe(directes)}
            DECLARE @l{vue} TABLE (Id int PRIMARY KEY, Numero int);
            INSERT INTO @l{vue} SELECT f.Id, i.{cle} FROM {table} AS f JOIN inserted AS i ON i.{cle} = {numero} WHERE {filtre};
            UPDATE f SET {string.Join(", ", ecrites.Select(c => $"{c.V3} = {c.Valeur}"))} FROM {table} AS f JOIN @l{vue} AS l ON l.Id = f.Id JOIN inserted AS i ON i.{cle} = l.Numero;
            {Autour("@l" + vue)}
            """);
        // Ce qui depend d'un depot part avec lui : RIG v2 n'avait pas de cle entre eux.
        var suites = table == "edi.DepotDemat"
            ? "DELETE FROM edi.PieceDepot WHERE IdDepotDemat IN (SELECT Id FROM @l); DELETE FROM edi.EchangeDepot WHERE IdDepotDemat IN (SELECT Id FROM @l); UPDATE edi.StructureAvocat SET IdDepotDemat = NULL WHERE IdDepotDemat IN (SELECT Id FROM @l);"
            : table == "edi.EchangeDepot" ? "UPDATE edi.EchangeDepot SET IdEchange = NULL WHERE IdEchange IN (SELECT Id FROM @l);" : "";
        yield return Declencheur("Retirer" + vue, vue, "DELETE", $"""
            DECLARE @l TABLE (Id int PRIMARY KEY);
            INSERT INTO @l SELECT f.Id FROM {table} AS f JOIN deleted AS d ON d.{cle} = {numero} WHERE {filtre};
            {suites}
            DELETE FROM {table} WHERE Id IN (SELECT Id FROM @l);
            """);
    }

    /// <summary>Une liste de codes : un code deja la est corrige.</summary>
    private static IEnumerable<string> UneListe(CarteTable t)
    {
        var (vue, cle) = (t.V3 + "V2", t.CleV2);
        var autres = t.Colonnes.Where(c => c.V2 != cle).ToArray();
        yield return Creer(t.Cible, vue, string.Join(", ", t.Colonnes.Select(c => $"{Lue(c)} AS {c.V2}").Concat(t.Ecartees.Select(e => e.V2).Select(c => $"CAST(NULL AS varchar(200)) AS {c}"))), $"{t.Cible} AS f ON 1 = 1 WHERE f.Code IS NOT NULL");
        var corriger = $"UPDATE f SET {string.Join(", ", autres.Select(c => $"{c.V3} = {EcriteDepuis(c)}"))} FROM {t.Cible} AS f JOIN inserted AS i ON RTRIM(i.{cle}) = f.Code;";
        yield return Declencheur("Poser" + vue, vue, "INSERT", $"""
            {corriger}
            INSERT INTO {t.Cible} ({string.Join(", ", t.Colonnes.Select(c => c.V3))}) SELECT {string.Join(", ", t.Colonnes.Select(EcriteDepuis))} FROM inserted AS i WHERE NOT EXISTS (SELECT 1 FROM {t.Cible} AS f WHERE f.Code = RTRIM(i.{cle}));
            """);
        yield return Declencheur("Corriger" + vue, vue, "UPDATE", corriger);
        yield return Declencheur("Retirer" + vue, vue, "DELETE", $"DELETE FROM {t.Cible} WHERE Code IN (SELECT RTRIM({cle}) FROM deleted);");
    }
}

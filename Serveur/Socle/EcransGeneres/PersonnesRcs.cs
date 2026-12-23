using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Import;
using RigV3Desktop;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES PERSONNES ET LEURS NOMS (lot 17 du plan-ed72ac5b, 22/12/2026 ; RCS-004, docs/reconstruction/modele-v3/personnes.md) : le seul endroit qui ecrit
/// rcs.Personne et rcs.Identite.
///
/// Une personne existe une fois ; une identite est son nom et son adresse a partir d'une date, et ne se modifie JAMAIS : un changement ajoute une ligne et la
/// declare courante. Ce qui visait l'ancienne (une procedure, une partie, une facture) garde donc le nom et l'adresse de sa date.
/// </summary>
internal static class PersonnesRcs
{
    public const string Morale = "Morale", Physique = "Physique";

    /// <summary>
    /// La condition SQL « ces deux identites sont la meme personne ». Une dette, une procedure ou une partie garde l'identite de sa date ; le dossier vise la
    /// courante. Les comparer par leur numero (« b.DBEND_ID_RPRTR = d.IdEntreprise ») perdait toutes les dettes d'une societe des qu'elle changeait de nom.
    /// </summary>
    /// <param name="colonne">La colonne cherchee (un index sert) ; <paramref name="connue"/> : l'identite dont on part, une colonne ou un parametre.</param>
    public static string MemePersonne(string colonne, string connue)
        => $"{colonne} IN (SELECT mp.Id FROM rcs.Identite AS mp JOIN rcs.Identite AS mc ON mc.IdPersonne = mp.IdPersonne WHERE mc.Id = {connue})";

    /// <summary>Les colonnes d'une identite qu'un changement recopie telles quelles.</summary>
    private static readonly string[] Colonnes =
    [
        "IdAdresse", "Civilite", "Patronyme", "Prenom", "NomUsage", "DateNaissance", "Denomination", "ComplementDenomination", "Sigle", "FormeJuridique", "CodeNaf", "SirenDeclare",
        "Prenoms", "Pseudonyme", "PrenomPseudonyme", "Surnom", "NaissanceNonControlee", "LieuNaissance", "DepartementNaissance", "ArrondissementNaissance", "PaysNaissance", "Nationalite",
        "SecondeNationalite", "TypePieceIdentite", "DatePieceIdentite", "NumeroPieceIdentite", "DenominationStatuts", "DenominationAbregee", "NomCommercial", "Enseigne",
    ];

    /// <summary>Les tables du dossier qui disent ce que l'inscrit declare au registre (RCS-006) : au plus une ligne par dossier, dans l'une des deux.</summary>
    private static readonly string[] Inscrits = ["rcs.DossierMorale", "rcs.DossierPhysique"];

    /// <summary>
    /// Une identite nouvelle, et sa personne. La personne est celle qui porte deja ce SIREN valide SOUS LE MEME NOM (la regle de l'import : jamais une
    /// ressemblance) ; sinon une personne neuve, qui prend le SIREN s'il est valide et libre. <paramref name="valeurs"/> : les colonnes de rcs.Identite.
    /// </summary>
    /// <returns>L'identifiant de l'identite : c'est elle que les roles visent.</returns>
    public static async Task<int> CreerAsync(GesteEnCours geste, string nature, Dictionary<string, object?> valeurs, CancellationToken ct)
    {
        var siren = valeurs.GetValueOrDefault("SirenDeclare") as string;
        var nom = valeurs.GetValueOrDefault("Denomination") as string;
        int? porteur = null;
        var memeNom = false;
        if (SirenValide(siren))
            await using (var r = await geste.LireAsync("""
                SELECT p.Id, CAST(CASE WHEN p.Nature = @nature AND EXISTS (SELECT 1 FROM rcs.Identite AS i WHERE i.IdPersonne = p.Id
                    AND UPPER(LTRIM(RTRIM(i.Denomination))) = UPPER(LTRIM(RTRIM(@nom)))) THEN 1 ELSE 0 END AS bit)
                FROM rcs.Personne AS p WHERE p.Siren = @siren
                """, ct, new SqlParameter("@siren", siren), new SqlParameter("@nature", nature), new SqlParameter("@nom", (object?)nom ?? DBNull.Value)))
                if (await r.ReadAsync(ct)) (porteur, memeNom) = (r.GetInt32(0), r.GetBoolean(1));
        if (porteur is { } deja && memeNom) return await AjouterAsync(geste, deja, valeurs, ct);
        var personne = await geste.InsererAsync("rcs.Personne", "Id", new Dictionary<string, object?>
        {
            ["Nature"] = nature, ["Siren"] = porteur is null && SirenValide(siren) ? siren : null,
        }, ct);
        return await AjouterAsync(geste, personne, valeurs, ct);
    }

    /// <summary>La meme personne, avec <paramref name="changements"/> : une identite de plus, courante, qui reprend tout le reste de l'ancienne. L'ancienne
    /// n'est pas touchee. Rend l'identifiant de la nouvelle ; l'appelant la donne au role qui change (le dossier), pas aux actes passes.</summary>
    /// <param name="courante">Elle devient le nom courant de la personne ; null : seulement si l'ancienne l'etait (le nom qu'un inscrit declare ne l'est pas toujours).</param>
    public static async Task<int> ChangerAsync(GesteEnCours geste, int idIdentite, Dictionary<string, object?> changements, CancellationToken ct, bool? courante = true)
    {
        var valeurs = new Dictionary<string, object?>();
        int personne;
        await using (var r = await geste.LireAsync($"SELECT IdPersonne, EstCourante, {string.Join(", ", Colonnes)} FROM rcs.Identite WHERE Id = @id", ct, new SqlParameter("@id", idIdentite)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"rcs.Identite {idIdentite.ToString(CultureInfo.InvariantCulture)} introuvable.");
            personne = r.GetInt32(0);
            courante ??= r.GetBoolean(1);
            for (var i = 0; i < Colonnes.Length; i++) valeurs[Colonnes[i]] = r.IsDBNull(i + 2) ? null : r.GetValue(i + 2);
        }
        foreach (var (colonne, valeur) in changements) valeurs[colonne] = valeur;
        return await AjouterAsync(geste, personne, valeurs, ct, courante.Value);
    }

    /// <summary>La personne d'un dossier change de nom ou d'adresse : <see cref="ChangerAsync"/>, et le dossier vise la nouvelle identite. Rien si le dossier n'a pas
    /// de personne (lien casse de la reprise).</summary>
    public static async Task ChangerDossierAsync(GesteEnCours geste, int idDossier, Dictionary<string, object?> changements, CancellationToken ct)
    {
        int? identite = null;
        await using (var r = await geste.LireAsync("SELECT i.Id FROM rcs.Dossier AS d JOIN rcs.Identite AS i ON i.Id = d.IdIdentite WHERE d.Id = @d", ct, new SqlParameter("@d", idDossier)))
            if (await r.ReadAsync(ct)) identite = r.GetInt32(0);
        if (identite is not { } ancienne) return;
        var nouvelle = await ChangerAsync(geste, ancienne, changements, ct);
        await geste.EcrireAsync("UPDATE rcs.Dossier SET IdIdentite = @i WHERE Id = @d", ct, new SqlParameter("@i", nouvelle), new SqlParameter("@d", idDossier));
        // Un dossier cree en V3 n'a qu'une identite, la sienne et celle qu'il declare : elles changent ensemble.
        foreach (var table in Inscrits)
            await geste.EcrireAsync($"UPDATE {table} SET IdIdentite = @i WHERE IdDossier = @d AND IdIdentite = @a", ct, new SqlParameter("@i", nouvelle),
                new SqlParameter("@d", idDossier), new SqlParameter("@a", ancienne));
    }

    /// <summary>
    /// Une formalite change le nom d'un inscrit : celui que le greffe donne a la personne (<paramref name="entreprise"/>) ET celui que le dossier declare au registre
    /// (<paramref name="declare"/>, imprime au Kbis). Un dossier repris de RIG v2 a une identite pour chacun ; un dossier cree en V3, une seule pour les deux.
    /// </summary>
    public static async Task ChangerInscritAsync(GesteEnCours geste, int idDossier, Dictionary<string, object?> entreprise, Dictionary<string, object?> declare, CancellationToken ct)
    {
        int? dossier = null;
        (string Table, int Identite)? inscrit = null;
        foreach (var table in Inscrits)
            await using (var r = await geste.LireAsync($"SELECT d.IdIdentite, x.IdIdentite FROM rcs.Dossier AS d JOIN {table} AS x ON x.IdDossier = d.Id WHERE d.Id = @d", ct, new SqlParameter("@d", idDossier)))
                if (await r.ReadAsync(ct)) (dossier, inscrit) = (r.IsDBNull(0) ? null : r.GetInt32(0), (table, r.GetInt32(1)));
        if (inscrit is not { } i || i.Identite == dossier)
        {
            await ChangerDossierAsync(geste, idDossier, new Dictionary<string, object?>([.. entreprise, .. declare.Where(c => !entreprise.ContainsKey(c.Key))]), ct);
            return;
        }
        await ChangerDossierAsync(geste, idDossier, entreprise, ct);
        var nouvelle = await ChangerAsync(geste, i.Identite, declare, ct, courante: null);
        await geste.EcrireAsync($"UPDATE {i.Table} SET IdIdentite = @i WHERE IdDossier = @d", ct, new SqlParameter("@i", nouvelle), new SqlParameter("@d", idDossier));
    }

    /// <summary>La fiche d'inscrit d'un dossier que la V3 cree (<paramref name="table"/> : rcs.DossierMorale ou rcs.DossierPhysique) : elle declare l'identite du dossier.</summary>
    public static async Task InscrireAsync(GesteEnCours geste, string table, int idDossier, Dictionary<string, object?> valeurs, CancellationToken ct)
    {
        int identite;
        await using (var r = await geste.LireAsync("SELECT IdIdentite FROM rcs.Dossier WHERE Id = @d AND IdIdentite IS NOT NULL", ct, new SqlParameter("@d", idDossier)))
            identite = await r.ReadAsync(ct) ? r.GetInt32(0) : throw new InvalidOperationException($"rcs.Dossier {idDossier.ToString(CultureInfo.InvariantCulture)} sans identite : rien a declarer.");
        await geste.InsererAsync(table, "IdDossier", new Dictionary<string, object?>(valeurs) { ["IdDossier"] = idDossier, ["IdIdentite"] = identite }, ct);
    }

    private static async Task<int> AjouterAsync(GesteEnCours geste, int personne, Dictionary<string, object?> valeurs, CancellationToken ct, bool courante = true)
    {
        if (courante) await geste.EcrireAsync("UPDATE rcs.Identite SET EstCourante = 0 WHERE IdPersonne = @p AND EstCourante = 1", ct, new SqlParameter("@p", personne));
        return await geste.InsererAsync("rcs.Identite", "Id",
            new Dictionary<string, object?>(valeurs) { ["IdPersonne"] = personne, ["DepuisLe"] = geste.Maintenant.Date, ["EstCourante"] = courante }, ct);
    }

    // ---------------------------------------------------------------- rapprocher, dissocier, corriger (TRA-015 ; Entreprises/GestesEntreprises.cs)

    /// <summary>
    /// L'agent a RECONNU deux fois la meme personne : <paramref name="disparue"/> rejoint <paramref name="gardee"/> (deux identites, une de chaque). Les noms de la
    /// disparue restent, plus aucun n'est courant : un acte passe se lit toujours sous le nom de sa date. Seule sa ligne de rcs.Personne s'efface.
    /// </summary>
    public static async Task ReunirAsync(SqlConnection cn, SqlTransaction tx, int disparue, int gardee, CancellationToken ct)
        => await JouerAsync(cn, tx, $"""
            DECLARE @p int = (SELECT IdPersonne FROM rcs.Identite WHERE Id = @disparue), @g int = (SELECT IdPersonne FROM rcs.Identite WHERE Id = @gardee);
            UPDATE rcs.Identite SET IdPersonne = @g, EstCourante = 0 WHERE IdPersonne = @p;
            DELETE FROM rcs.Personne WHERE Id = @p;
            -- Deux fiches au meme SIREN : une seule le portait. S'il est parti avec la disparue, la gardee, qui le declare aussi, le prend.
            {PrendreSonSiren}
            SELECT @g;
            """, ct, new SqlParameter("@disparue", disparue), new SqlParameter("@gardee", gardee));

    /// <summary>L'agent a vu DEUX personnes dans une : une personne neuve, au nom et a l'adresse de <paramref name="idIdentite"/> avec
    /// <paramref name="changements"/> ; <paramref name="nature"/> null : la meme. Elle prend le SIREN s'il est libre. Rend l'identifiant de son identite.</summary>
    public static async Task<int> DetacherAsync(SqlConnection cn, SqlTransaction tx, int idIdentite, string? nature, Dictionary<string, object?> changements, DateTime jour,
                                                CancellationToken ct)
        => await JouerAsync(cn, tx, $"""
            DECLARE @g int;
            INSERT INTO rcs.Personne (Nature) SELECT ISNULL(@nature, p.Nature) FROM rcs.Identite AS i JOIN rcs.Personne AS p ON p.Id = i.IdPersonne WHERE i.Id = @id;
            SET @g = CAST(SCOPE_IDENTITY() AS int);
            {Copier(changements)}
            {PrendreSonSiren}
            SELECT @nouvelle;
            """, ct, [new("@id", idIdentite), new("@nature", (object?)nature ?? DBNull.Value), new("@jour", jour.Date), .. Parametres(changements)]);

    /// <summary>La personne de <paramref name="idIdentite"/> est CORRIGEE : une identite de plus, courante, avec <paramref name="changements"/> ; tous ses dossiers
    /// la visent, les actes passes gardent celle de leur date. Son SIREN suit celui qu'elle declare. Rend l'identifiant de la nouvelle identite.</summary>
    public static async Task<int> CorrigerAsync(SqlConnection cn, SqlTransaction tx, int idIdentite, string nature, Dictionary<string, object?> changements, DateTime jour,
                                                CancellationToken ct)
        => await JouerAsync(cn, tx, $"""
            DECLARE @g int = (SELECT IdPersonne FROM rcs.Identite WHERE Id = @id);
            UPDATE rcs.Personne SET Nature = @nature WHERE Id = @g AND Nature <> @nature;
            UPDATE rcs.Identite SET EstCourante = 0 WHERE IdPersonne = @g AND EstCourante = 1;
            {Copier(changements)}
            UPDATE rcs.Dossier SET IdIdentite = @nouvelle WHERE IdIdentite IN (SELECT Id FROM rcs.Identite WHERE IdPersonne = @g AND Id <> @nouvelle);
            -- Un SIREN corrige : l'ancien n'est plus le sien. Un SIREN que l'agent n'a pas touche ne change rien.
            UPDATE p SET Siren = NULL FROM rcs.Personne AS p JOIN rcs.Identite AS a ON a.Id = @id JOIN rcs.Identite AS n ON n.Id = @nouvelle
            WHERE p.Id = @g AND ISNULL(a.SirenDeclare, '') <> ISNULL(n.SirenDeclare, '');
            {PrendreSonSiren}
            SELECT @nouvelle;
            """, ct, [new("@id", idIdentite), new("@nature", nature), new("@jour", jour.Date), .. Parametres(changements)]);

    /// <summary>
    /// Une correction de la fiche « Informations du dossier » sur ce qu'un inscrit declare au registre (son nom, son etat civil) : une identite de plus, que sa fiche d'inscrit
    /// vise ; le dossier aussi, quand il n'a qu'elle (un dossier cree en V3). <paramref name="vue"/> : rcs.InscritMoral ou rcs.InscritPhysique ; <paramref name="inscrit"/> : son IdInscrit.
    /// </summary>
    public static async Task CorrigerInscritAsync(SqlConnection cn, SqlTransaction tx, string vue, int inscrit, Dictionary<string, object?> changements, DateTime jour, CancellationToken ct)
        => await JouerAsync(cn, tx, $"""
            DECLARE @d int, @id int, @g int, @courante bit;
            SELECT @d = v.IdDossier, @id = v.IdIdentite, @g = i.IdPersonne, @courante = i.EstCourante FROM {vue} AS v JOIN rcs.Identite AS i ON i.Id = v.IdIdentite WHERE v.IdInscrit = @inscrit;
            UPDATE rcs.Identite SET EstCourante = 0 WHERE Id = @id;
            {Copier(changements, "@courante")}
            UPDATE {TableDe(vue)} SET IdIdentite = @nouvelle WHERE IdDossier = @d;
            UPDATE rcs.Dossier SET IdIdentite = @nouvelle WHERE Id = @d AND IdIdentite = @id;
            SELECT @nouvelle;
            """, ct, [new("@inscrit", inscrit), new("@jour", jour.Date), .. Parametres(changements)]);

    /// <summary>Une colonne d'une vue d'inscrit (RCS-006) qui vient de son identite.</summary>
    public static bool SurIdentite(string vue, string colonne) => TableDe(vue) != vue && Colonnes.Contains(colonne, StringComparer.Ordinal);

    /// <summary>La table du dossier qu'une vue d'inscrit lit ; toute autre table : elle-meme.</summary>
    public static string TableDe(string vue) => vue switch { "rcs.InscritMoral" => Inscrits[0], "rcs.InscritPhysique" => Inscrits[1], _ => vue };

    /// <summary>La cle de la fiche dans cette table (IdInscrit de la vue) ; null pour toute autre table.</summary>
    public static string? CleDe(string vue) => TableDe(vue) == vue ? null : "ISNULL(IdV2, IdDossier)";

    /// <summary>« @nouvelle » : une identite courante de la personne « @g », copie de « @id » ou les colonnes changees prennent leur parametre.</summary>
    private static string Copier(Dictionary<string, object?> changements, string courante = "1")
        => $"""
            INSERT INTO rcs.Identite (IdPersonne, DepuisLe, EstCourante, {string.Join(", ", Colonnes)})
            SELECT @g, @jour, {courante}, {string.Join(", ", Colonnes.Select(c => changements.ContainsKey(c) ? "@" + c : c))} FROM rcs.Identite WHERE Id = @id;
            DECLARE @nouvelle int = CAST(SCOPE_IDENTITY() AS int);
            """;

    private static IEnumerable<SqlParameter> Parametres(Dictionary<string, object?> changements)
        => changements.Select(c => new SqlParameter("@" + c.Key, c.Value ?? DBNull.Value));

    /// <summary>La personne « @g » prend le SIREN de son identite courante, s'il est juste et que nul autre ne le porte.</summary>
    private static readonly string PrendreSonSiren = $"""
            UPDATE p SET Siren = i.SirenDeclare FROM rcs.Personne AS p JOIN rcs.Identite AS i ON i.IdPersonne = p.Id AND i.EstCourante = 1
            WHERE p.Id = @g AND p.Siren IS NULL AND {ReglesPersonnes.Valide("i.SirenDeclare")} AND NOT EXISTS (SELECT 1 FROM rcs.Personne AS q WHERE q.Siren = i.SirenDeclare);
            """;

    private static async Task<int> JouerAsync(SqlConnection cn, SqlTransaction tx, string sql, CancellationToken ct, params SqlParameter[] parametres)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddRange(parametres);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Un type de voie tape hors de la liste : le refus a montrer, null s'il y est (ou s'il est vide). RIG v2 l'acceptait ; une adresse de la V3 ne peut
    /// plus en porter un (FK_Adresse_TypeVoie), et sans ce controle l'agent ne verrait qu'une erreur technique.</summary>
    public static async Task<string?> TypeVoieInconnuAsync(GesteEnCours geste, string saisi, CancellationToken ct)
        => saisi.Trim() is { Length: > 0 } code && await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("TYPE_VOIE"), code, ct)
            ? $"« {code} » n'est pas un type de voie de la liste (R pour rue, AV pour avenue, BD pour boulevard)." : null;

    /// <summary>Un pays de naissance tape hors de la liste (jumeau de <see cref="TypeVoieInconnuAsync"/> : FK_Identite_PaysNaissance).</summary>
    public static async Task<string?> PaysInconnuAsync(GesteEnCours geste, string? saisi, CancellationToken ct)
        => saisi?.Trim() is { Length: > 0 } code && await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("PAYS"), code, ct)
            ? $"« {code} » n'est pas un pays de la liste (FRA pour la France)." : null;

    /// <summary>Une nationalite tapee hors de la liste (FK_Identite_Nationalite).</summary>
    public static async Task<string?> NationaliteInconnueAsync(GesteEnCours geste, string? saisie, CancellationToken ct)
        => saisie?.Trim() is { Length: > 0 } code && await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("NATIONALITE"), code, ct)
            ? $"« {code} » n'est pas une nationalité de la liste (FRA pour française)." : null;

    /// <summary>Un SIREN qui peut designer une personne : neuf chiffres, rien d'autre, et une cle juste (la regle de l'import, ReglesPersonnes.cs).</summary>
    private static bool SirenValide(string? siren) => siren is { Length: 9 } && siren != "000000000" && VraisemblanceDossier.SirenValide(siren);
}

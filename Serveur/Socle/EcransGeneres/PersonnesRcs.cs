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
    /// courante. Les comparer par leur numero (« p.IdIdentite = d.IdIdentite ») perdait toutes les dettes d'une societe des qu'elle changeait de nom.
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
    /// <param name="entreprise">Faux : connue par sa seule fonction (un dirigeant, un representant, un beneficiaire), hors de la recherche des entreprises ; une entreprise
    /// deja connue garde alors son nom courant.</param>
    /// <returns>L'identifiant de l'identite : c'est elle que les roles visent.</returns>
    public static async Task<int> CreerAsync(GesteEnCours geste, string nature, Dictionary<string, object?> valeurs, CancellationToken ct, bool entreprise = true)
    {
        var siren = valeurs.GetValueOrDefault("SirenDeclare") as string;
        var nom = valeurs.GetValueOrDefault("Denomination") as string;
        int? porteur = null;
        var (memeNom, connue) = (false, false);
        if (SirenValide(siren))
            await using (var r = await geste.LireAsync("""
                SELECT p.Id, CAST(CASE WHEN p.Nature = @nature AND EXISTS (SELECT 1 FROM rcs.Identite AS i WHERE i.IdPersonne = p.Id
                    AND UPPER(LTRIM(RTRIM(i.Denomination))) = UPPER(LTRIM(RTRIM(@nom)))) THEN 1 ELSE 0 END AS bit), p.EstEntreprise
                FROM rcs.Personne AS p WHERE p.Siren = @siren
                """, ct, new SqlParameter("@siren", siren), new SqlParameter("@nature", nature), new SqlParameter("@nom", (object?)nom ?? DBNull.Value)))
                if (await r.ReadAsync(ct)) (porteur, memeNom, connue) = (r.GetInt32(0), r.GetBoolean(1), r.GetBoolean(2));
        if (porteur is { } deja && memeNom)
        {
            if (entreprise && !connue) await geste.EcrireAsync("UPDATE rcs.Personne SET EstEntreprise = 1 WHERE Id = @p", ct, new SqlParameter("@p", deja));
            return await AjouterAsync(geste, deja, valeurs, ct, courante: entreprise || !connue);
        }
        var personne = await geste.InsererAsync("rcs.Personne", "Id", new Dictionary<string, object?>
        {
            ["Nature"] = nature, ["Siren"] = porteur is null && SirenValide(siren) ? siren : null, ["EstEntreprise"] = entreprise,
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
            identite = await r.ReadAsync(ct) ? r.GetInt32(0) : throw new InvalidOperationException($"rcs.Dossier {idDossier.ToString(CultureInfo.InvariantCulture)} sans identité : rien à déclarer.");
        await geste.InsererAsync(table, "IdDossier", new Dictionary<string, object?>(valeurs) { ["IdDossier"] = idDossier, ["IdIdentite"] = identite }, ct);
    }

    /// <summary>L'identite <paramref name="id"/>, ou, quand elle nomme une personne morale sans civilite (le registre n'en ecrit pas), la meme a la civilite « PM » que RIG v2 donne a un dirigeant
    /// recopie dans une procedure : sans elle, les listes et les textes de la procedure l'ecartent. Le nom courant de la personne ne change pas.</summary>
    public static async Task<int> AvecCiviliteAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, object?>();
        int personne;
        await using (var r = await geste.LireAsync($"SELECT IdPersonne, {string.Join(", ", Colonnes)} FROM rcs.Identite WHERE Id = @id AND Denomination IS NOT NULL AND Civilite IS NULL", ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return id;
            personne = r.GetInt32(0);
            for (var i = 1; i < r.FieldCount; i++) valeurs[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        }
        valeurs["Civilite"] = "PM";
        return await AjouterAsync(geste, personne, valeurs, ct, courante: false);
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

    /// <summary>Une vue qui rend un role et le nom de qui le tient (RCS-006, RCS-008, RCS-009) : la table du role, la cle de sa ligne dans cette table, et sa colonne vers l'identite.</summary>
    private sealed record Role(string Table, string Cle, string Identite, bool EstInscrit = false);

    private static readonly Dictionary<string, Role> Roles = new(StringComparer.Ordinal)
    {
        ["rcs.InscritMoral"] = new(Inscrits[0], "ISNULL(IdV2, IdDossier)", "IdIdentite", EstInscrit: true),
        ["rcs.InscritPhysique"] = new(Inscrits[1], "ISNULL(IdV2, IdDossier)", "IdIdentite", EstInscrit: true),
        ["rcs.DirigeantNomme"] = new("rcs.Dirigeant", "Id", "IdIdentite"),
        ["rcs.RepresentantNomme"] = new("rcs.RepresentantPermanent", "Id", "IdIdentite"),
        ["rcs.BeneficiaireNomme"] = new("rcs.BeneficiaireEffectif", "Id", "IdIdentite"),
        ["rcs.EntourageNomme"] = new("rcs.Entourage", "Id", "IdIdentite"),
        ["rcs.PartieSureteNommee"] = new("rcs.PartieSurete", "Id", "IdIdentite"),
        ["rcs.PartsNantiesNommees"] = new("rcs.PartsNanties", "Id", "IdIdentite"),
        ["rcs.ContratAppuiNomme"] = new("rcs.ContratAppui", "Id", "IdIdentiteResponsable"),
        ["rcs.SituationNommee"] = new("rcs.SituationMatrimoniale", "Id", "IdIdentiteConjoint"),
        ["pcol.Juge"] = new("pcol.Magistrat", "Id", "IdIdentite"),
        ["pcol.Parquetier"] = new("pcol.Magistrat", "Id", "IdIdentite"),
        ["pcol.MandataireNomme"] = new("pcol.MandataireJudiciaire", "Id", "IdIdentite"),
        ["pcol.DirigeantProcedure"] = new("pcol.ActeurProcedure", "Id", "IdIdentite"),
        ["pcol.EntourageProcedure"] = new("pcol.ActeurProcedure", "Id", "IdIdentite"),
        ["pcol.IntervenantProcedure"] = new("pcol.ActeurProcedure", "Id", "IdIdentite"),
        ["rcs.IntervenantHabituel"] = new("rcs.Repertoire", "Id", "IdIdentite"),
        ["rcs.PartieHabituelle"] = new("rcs.Repertoire", "Id", "IdIdentite"),
        ["pcol.PartieNommee"] = new("pcol.Partie", "Id", "IdIdentite"),
        ["pcol.AvocatNomme"] = new("pcol.Mandataire", "Id", "IdIdentite"),
        ["pcol.CreanceNommee"] = new("pcol.Creance", "Id", "IdIdentite"),
        ["pcol.ExpertNomme"] = new("pcol.Expert", "Id", "IdIdentite"),
        ["pcol.ParticipantNomme"] = new("pcol.ParticipantMesure", "Id", "IdIdentite"),
        ["fac.ClientNomme"] = new("fac.Client", "Id", "IdIdentite"),
        ["fac.PayeurNomme"] = new("fac.Payeur", "Id", "IdIdentite"),
    };

    /// <summary>
    /// Une correction de la fiche « Informations du dossier » sur le nom ou l'etat civil de qui tient un role (un inscrit, un dirigeant, son representant, un conjoint, un beneficiaire) : une
    /// identite de plus, que la ligne <paramref name="ligne"/> de <paramref name="vue"/> vise, elle seule ; le dossier aussi, quand il n'avait que celle-la (un dossier cree en
    /// V3). Un conjoint jamais nomme gagne sa personne.
    /// </summary>
    public static async Task CorrigerRoleAsync(SqlConnection cn, SqlTransaction tx, string vue, int ligne, Dictionary<string, object?> changements, DateTime jour, CancellationToken ct)
    {
        var role = Roles[vue];
        await JouerAsync(cn, tx, $"""
            DECLARE @id int = (SELECT {role.Identite} FROM {role.Table} WHERE {role.Cle} = @ligne), @g int, @courante bit;
            SELECT @g = IdPersonne, @courante = EstCourante FROM rcs.Identite WHERE Id = @id;
            IF @g IS NULL
            BEGIN
                INSERT INTO rcs.Personne (Nature, EstEntreprise) VALUES (N'{Physique}', 0);
                SELECT @g = CAST(SCOPE_IDENTITY() AS int), @courante = 1;
            END;
            UPDATE rcs.Identite SET EstCourante = 0 WHERE Id = @id;
            {Copier(changements, "@courante")}
            UPDATE {role.Table} SET {role.Identite} = @nouvelle WHERE {role.Cle} = @ligne;
            {(role.EstInscrit ? $"UPDATE rcs.Dossier SET IdIdentite = @nouvelle WHERE IdIdentite = @id AND Id = (SELECT IdDossier FROM {role.Table} WHERE {role.Cle} = @ligne);" : "")}
            SELECT @nouvelle;
            """, ct, [new("@ligne", ligne), new("@jour", jour.Date), .. Parametres(changements)]);
    }

    /// <summary>Une ligne de plus dans un role (une partie d'une surete, des parts nanties), <paramref name="valeurs"/> aux noms des colonnes de sa vue : celles du nom font une identite,
    /// les autres vont dans la table du role.</summary>
    /// <param name="connue">L'identite d'une personne que la base connait : c'est elle, sous le nom que le role ecrit ; son nom courant ne change pas. Null : <see cref="CreerAsync"/>.</param>
    public static async Task<int> AjouterRoleAsync(GesteEnCours geste, string vue, Dictionary<string, object?> valeurs, CancellationToken ct, int? connue = null)
    {
        var (nom, propres) = Separer(vue, valeurs);
        var role = Roles[vue];
        var morale = nom.GetValueOrDefault("Civilite") is "PM" || nom.GetValueOrDefault("Denomination") is string { Length: > 0 } && nom.GetValueOrDefault("Civilite") is null;
        int? personne = null;
        if (connue is { } c)
            await using (var r = await geste.LireAsync("SELECT IdPersonne FROM rcs.Identite WHERE Id = @id", ct, new SqlParameter("@id", c)))
                if (await r.ReadAsync(ct)) personne = r.GetInt32(0);
        propres[role.Identite] = personne is { } p ? await AjouterAsync(geste, p, nom, ct, courante: false) : await CreerAsync(geste, morale ? Morale : Physique, nom, ct, entreprise: false);
        return await geste.InsererAsync(role.Table, role.Cle, propres, ct);
    }

    /// <summary>Une ligne d'un role est corrigee, <paramref name="valeurs"/> aux noms des colonnes de sa vue. Un nom corrige est une identite de plus, qui ne devient le nom courant de la
    /// personne que si l'ancienne l'etait : le nom d'un debiteur sur une inscription n'est pas celui de l'entreprise.</summary>
    public static async Task ChangerRoleAsync(GesteEnCours geste, string vue, int ligne, Dictionary<string, object?> valeurs, CancellationToken ct)
    {
        var (nom, propres) = Separer(vue, valeurs);
        var role = Roles[vue];
        if (nom.Count > 0)
        {
            int identite;
            await using (var r = await geste.LireAsync($"SELECT {role.Identite} FROM {role.Table} WHERE {role.Cle} = @l", ct, new SqlParameter("@l", ligne)))
                identite = await r.ReadAsync(ct) ? r.GetInt32(0) : throw new InvalidOperationException($"{role.Table} {ligne.ToString(CultureInfo.InvariantCulture)} introuvable.");
            propres[role.Identite] = await ChangerAsync(geste, identite, nom, ct, courante: null);
        }
        if (propres.Count == 0) return;
        await geste.EcrireAsync($"UPDATE {role.Table} SET {string.Join(", ", propres.Keys.Select(c => $"{c} = @{c}"))} WHERE {role.Cle} = @ligne", ct,
            [.. Parametres(propres), new SqlParameter("@ligne", ligne)]);
    }

    /// <summary>La ligne <paramref name="ligne"/> de <paramref name="vue"/> passe a une AUTRE personne, celle de l'identite <paramref name="cible"/>, SOUS LE NOM QU'ELLE PORTAIT (un transfert d'inscriptions ne change
    /// que l'entreprise du debiteur, jamais son nom, ULT_9TRA_INS.cls) : une identite de plus chez elle, qui n'est pas son nom courant.</summary>
    public static async Task TransfererRoleAsync(GesteEnCours geste, string vue, int ligne, int cible, CancellationToken ct)
    {
        var role = Roles[vue];
        int personne;
        await using (var r = await geste.LireAsync("SELECT IdPersonne FROM rcs.Identite WHERE Id = @id", ct, new SqlParameter("@id", cible)))
            personne = await r.ReadAsync(ct) ? r.GetInt32(0) : throw new InvalidOperationException($"rcs.Identite {cible.ToString(CultureInfo.InvariantCulture)} introuvable.");
        var nom = new Dictionary<string, object?>();
        await using (var r = await geste.LireAsync($"SELECT {string.Join(", ", Colonnes.Select(c => "i." + c))} FROM {role.Table} AS x JOIN rcs.Identite AS i ON i.Id = x.{role.Identite} WHERE x.{role.Cle} = @l", ct,
                         new SqlParameter("@l", ligne)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"{role.Table} {ligne.ToString(CultureInfo.InvariantCulture)} introuvable.");
            for (var i = 0; i < Colonnes.Length; i++) nom[Colonnes[i]] = r.IsDBNull(i) ? null : r.GetValue(i);
        }
        var identite = await AjouterAsync(geste, personne, nom, ct, courante: false);
        await geste.EcrireAsync($"UPDATE {role.Table} SET {role.Identite} = @i WHERE {role.Cle} = @l", ct, new SqlParameter("@i", identite), new SqlParameter("@l", ligne));
    }

    /// <summary>Les valeurs d'un role, partagees entre son nom (aux colonnes de rcs.Identite) et ce qui est a lui. Les vues disent « Siren » le SIREN declare.</summary>
    private static (Dictionary<string, object?> Nom, Dictionary<string, object?> Propres) Separer(string vue, Dictionary<string, object?> valeurs)
    {
        bool DuNom(string c) => c == "Siren" || SurIdentite(vue, c);
        return (valeurs.Where(v => DuNom(v.Key)).ToDictionary(v => v.Key == "Siren" ? "SirenDeclare" : v.Key, v => v.Value), valeurs.Where(v => !DuNom(v.Key)).ToDictionary(v => v.Key, v => v.Value));
    }

    /// <summary>Une colonne d'une vue de role qui vient de l'identite. L'adresse est celle du role.</summary>
    public static bool SurIdentite(string vue, string colonne) => Roles.ContainsKey(vue) && colonne != "IdAdresse" && Colonnes.Contains(colonne, StringComparer.Ordinal);

    /// <summary>La table du role qu'une vue lit ; toute autre table : elle-meme.</summary>
    public static string TableDe(string vue) => Roles.TryGetValue(vue, out var role) ? role.Table : vue;

    /// <summary>La cle de la ligne dans cette table ; null pour toute autre table.</summary>
    public static string? CleDe(string vue) => Roles.TryGetValue(vue, out var role) ? role.Cle : null;

    /// <summary>« @nouvelle » : une identite courante de la personne « @g », copie de « @id » (rien si elle est NULL) ou les colonnes changees prennent leur parametre.</summary>
    private static string Copier(Dictionary<string, object?> changements, string courante = "1")
        => $"""
            INSERT INTO rcs.Identite (IdPersonne, DepuisLe, EstCourante, {string.Join(", ", Colonnes)})
            SELECT @g, @jour, {courante}, {string.Join(", ", Colonnes.Select(c => changements.ContainsKey(c) ? "@" + c : c))} FROM (SELECT @id AS Source) AS s LEFT JOIN rcs.Identite ON Id = s.Source;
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

    /// <summary>L'etat civil saisi d'une personne : le premier code hors de sa liste (la civilite, le pays de naissance, la nationalite), a montrer tel quel.</summary>
    public static async Task<string?> EtatCivilInconnuAsync(GesteEnCours geste, string? civilite, string? pays, string? nationalite, CancellationToken ct)
        => await CiviliteInconnueAsync(geste, civilite, ct) ?? await PaysInconnuAsync(geste, pays, ct) ?? await NationaliteInconnueAsync(geste, nationalite, ct);

    /// <summary>Une civilite tapee hors de la liste (FK_Identite_Civilite).</summary>
    public static async Task<string?> CiviliteInconnueAsync(GesteEnCours geste, string? saisie, CancellationToken ct)
        => saisie?.Trim() is { Length: > 0 } code && await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("CIVILITE"), code, ct)
            ? $"« {code} » n'est pas une civilité de la liste (MR ou MME)." : null;

    /// <summary>Un SIREN qui peut designer une personne : neuf chiffres, rien d'autre, et une cle juste (la regle de l'import, ReglesPersonnes.cs).</summary>
    internal static bool SirenValide(string? siren) => siren is { Length: 9 } && siren != "000000000" && VraisemblanceDossier.SirenValide(siren);
}

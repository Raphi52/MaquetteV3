using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3Desktop;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES PERSONNES ET LEURS NOMS (lot 17 du plan-ed72ac5b, 22/12/2026 ; RCS-004, docs/reconstruction/modele-v3/personnes.md) : le seul endroit qui ecrit
/// rcs.Personne et rcs.Identite.
///
/// Une personne existe une fois ; une identite est son nom et son adresse a partir d'une date, et ne se modifie JAMAIS : un changement ajoute une ligne et la
/// declare courante. Ce qui visait l'ancienne (une procedure, une partie, une facture) garde donc le nom et l'adresse de sa date.
/// Les trois gestes de TRA-015 (Serveur/Socle/Entreprises/GestesEntreprises.cs) y ecrivent aussi : <see cref="ReunirAsync"/>, <see cref="SeparerAsync"/>,
/// <see cref="ChangerPersonneAsync"/>.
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
        ["IdAdresse", "Civilite", "Patronyme", "Prenom", "NomUsage", "DateNaissance", "Denomination", "ComplementDenomination", "Sigle", "FormeJuridique", "CodeNaf", "SirenDeclare"];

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
    public static async Task<int> ChangerAsync(GesteEnCours geste, int idIdentite, Dictionary<string, object?> changements, CancellationToken ct)
    {
        var (personne, _, valeurs) = await LireIdentiteAsync(geste, idIdentite, changements, ct);
        return await AjouterAsync(geste, personne, valeurs, ct);
    }

    /// <summary>
    /// TOUTE la personne change de nom (« Corriger l'entreprise », XENTREP de RIG v2 ; TRA-015, lot 39 du plan-78e3a1ea) : <see cref="ChangerAsync"/>, puis
    /// CHACUN de ses dossiers vise la nouvelle identite -- RIG v2 corrigeait la fiche que tous ses dossiers partageaient. Un SIREN change
    /// (<c>SirenDeclare</c>) devient celui de la personne s'il est valide et qu'aucune autre ne le porte ; sinon elle n'en a plus et le SIREN ecrit reste
    /// lisible, comme a l'import. Rend l'identifiant de la nouvelle identite.
    /// </summary>
    public static async Task<int> ChangerPersonneAsync(GesteEnCours geste, int idIdentite, Dictionary<string, object?> changements, CancellationToken ct)
    {
        var (personne, avant, valeurs) = await LireIdentiteAsync(geste, idIdentite, changements, ct);
        var nouvelle = await AjouterAsync(geste, personne, valeurs, ct);
        var siren = valeurs["SirenDeclare"] as string;
        if (!string.Equals(siren, avant["SirenDeclare"] as string, StringComparison.Ordinal))
            await geste.EcrireAsync("UPDATE rcs.Personne SET Siren = @s WHERE Id = @p", ct, new SqlParameter("@p", personne),
                new SqlParameter("@s", await SirenLibreAsync(geste, siren, personne, ct) ? siren! : DBNull.Value));
        await geste.EcrireAsync("UPDATE rec.DossierRcs SET IdEntreprise = @n WHERE IdEntreprise IN (SELECT i.Id FROM rcs.Identite AS i WHERE i.IdPersonne = @p)", ct,
            new SqlParameter("@n", nouvelle), new SqlParameter("@p", personne));
        return nouvelle;
    }

    /// <summary>
    /// UNE AUTRE PERSONNE (« Dissocier », RCS_DISS de RIG v2 ; TRA-015) : une personne neuve, de la meme nature que celle de <paramref name="idIdentite"/>, et son
    /// identite courante, qui reprend l'ancienne (adresse, naissance, complement) avec <paramref name="changements"/>. Jamais reunie a une autre, meme sous le
    /// meme SIREN et le meme nom (<see cref="CreerAsync"/> le ferait) : l'agent vient de dire que ce n'est pas la meme. Elle prend le SIREN s'il est valide et
    /// libre ; sinon il reste ecrit (<c>SirenDeclare</c>), a regarder par le greffe. Rend l'identifiant de l'identite ; l'appelant y pose le dossier.
    /// </summary>
    public static async Task<int> SeparerAsync(GesteEnCours geste, int idIdentite, Dictionary<string, object?> changements, CancellationToken ct)
    {
        var (personne, _, valeurs) = await LireIdentiteAsync(geste, idIdentite, changements, ct);
        string nature;
        await using (var r = await geste.LireAsync("SELECT Nature FROM rcs.Personne WHERE Id = @p", ct, new SqlParameter("@p", personne)))
        {
            await r.ReadAsync(ct);
            nature = r.GetString(0);
        }
        var siren = valeurs["SirenDeclare"] as string;
        var neuve = await geste.InsererAsync("rcs.Personne", "Id", new Dictionary<string, object?>
        {
            ["Nature"] = nature, ["Siren"] = await SirenLibreAsync(geste, siren, null, ct) ? siren : null,
        }, ct);
        return await AjouterAsync(geste, neuve, valeurs, ct);
    }

    /// <summary>
    /// LA MEME PERSONNE (« Rapprocher », RCS_RAPP de RIG v2 ; TRA-015) : l'agent dit que <paramref name="rapprochee"/> est <paramref name="gardee"/>. Ce que l'import
    /// fait d'une fiche en double (ReglesPersonnes, « une fiche reunie en garde un nom passe ») : ses identites deviennent des noms passes de la gardee
    /// (<c>EstCourante = 0</c>), qui garde le sien ; elle prend son SIREN si elle n'en a pas ; la rapprochee est supprimee. Aucune identite n'est effacee : ce qui
    /// la vise (un acte, une dette) garde le nom de sa date et se retrouve par <see cref="MemePersonne"/>. RIG v2 supprimait la fiche (ULT_1RAPPROCHE.cls).
    /// </summary>
    public static async Task ReunirAsync(GesteEnCours geste, int rapprochee, int gardee, CancellationToken ct)
    {
        if (rapprochee == gardee) throw new InvalidOperationException($"rcs.Personne {rapprochee.ToString(CultureInfo.InvariantCulture)} : une personne ne se reunit pas a elle-meme.");
        string? siren = null;
        await using (var r = await geste.LireAsync("SELECT Siren FROM rcs.Personne WHERE Id = @r", ct, new SqlParameter("@r", rapprochee)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) siren = r.GetString(0);
        await geste.EcrireAsync("UPDATE rcs.Identite SET IdPersonne = @g, EstCourante = 0 WHERE IdPersonne = @r", ct,
            new SqlParameter("@g", gardee), new SqlParameter("@r", rapprochee));
        if (siren is not null)
        {
            await geste.EcrireAsync("UPDATE rcs.Personne SET Siren = NULL WHERE Id = @r", ct, new SqlParameter("@r", rapprochee));
            await geste.EcrireAsync("UPDATE rcs.Personne SET Siren = @s WHERE Id = @g AND Siren IS NULL", ct, new SqlParameter("@g", gardee), new SqlParameter("@s", siren));
        }
        await geste.EcrireAsync("DELETE FROM rcs.Personne WHERE Id = @r", ct, new SqlParameter("@r", rapprochee));
    }

    /// <summary>La personne de l'identite <paramref name="idIdentite"/>, ses colonnes avant, et ces colonnes avec <paramref name="changements"/>.</summary>
    private static async Task<(int Personne, Dictionary<string, object?> Avant, Dictionary<string, object?> Apres)> LireIdentiteAsync(
        GesteEnCours geste, int idIdentite, Dictionary<string, object?> changements, CancellationToken ct)
    {
        var avant = new Dictionary<string, object?>();
        int personne;
        await using (var r = await geste.LireAsync($"SELECT IdPersonne, {string.Join(", ", Colonnes)} FROM rcs.Identite WHERE Id = @id", ct, new SqlParameter("@id", idIdentite)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"rcs.Identite {idIdentite.ToString(CultureInfo.InvariantCulture)} introuvable.");
            personne = r.GetInt32(0);
            for (var i = 0; i < Colonnes.Length; i++) avant[Colonnes[i]] = r.IsDBNull(i + 1) ? null : r.GetValue(i + 1);
        }
        var apres = new Dictionary<string, object?>(avant);
        foreach (var (colonne, valeur) in changements) apres[colonne] = valeur;
        return (personne, avant, apres);
    }

    /// <summary>Le SIREN peut-il etre celui d'une personne : valide, et porte par aucune autre que <paramref name="sauf"/> ?</summary>
    private static async Task<bool> SirenLibreAsync(GesteEnCours geste, string? siren, int? sauf, CancellationToken ct)
    {
        if (!SirenValide(siren)) return false;
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM rcs.Personne WHERE Siren = @s AND Id <> @sauf", ct,
            new SqlParameter("@s", siren), new SqlParameter("@sauf", sauf ?? 0));
        await r.ReadAsync(ct);
        return r.GetInt32(0) == 0;
    }

    /// <summary>La personne d'un dossier change de nom ou d'adresse : <see cref="ChangerAsync"/>, et le dossier vise la nouvelle identite. Rien si le dossier n'a pas
    /// de personne (lien casse de la reprise).</summary>
    public static async Task ChangerDossierAsync(GesteEnCours geste, int idDossier, Dictionary<string, object?> changements, CancellationToken ct)
    {
        int? identite = null;
        await using (var r = await geste.LireAsync("SELECT i.Id FROM rec.DossierRcs AS d JOIN rcs.Identite AS i ON i.Id = d.IdEntreprise WHERE d.Id = @d", ct, new SqlParameter("@d", idDossier)))
            if (await r.ReadAsync(ct)) identite = r.GetInt32(0);
        if (identite is not { } ancienne) return;
        var nouvelle = await ChangerAsync(geste, ancienne, changements, ct);
        await geste.EcrireAsync("UPDATE rec.DossierRcs SET IdEntreprise = @i WHERE Id = @d", ct, new SqlParameter("@i", nouvelle), new SqlParameter("@d", idDossier));
    }

    private static async Task<int> AjouterAsync(GesteEnCours geste, int personne, Dictionary<string, object?> valeurs, CancellationToken ct)
    {
        await geste.EcrireAsync("UPDATE rcs.Identite SET EstCourante = 0 WHERE IdPersonne = @p AND EstCourante = 1", ct, new SqlParameter("@p", personne));
        return await geste.InsererAsync("rcs.Identite", "Id",
            new Dictionary<string, object?>(valeurs) { ["IdPersonne"] = personne, ["DepuisLe"] = geste.Maintenant.Date, ["EstCourante"] = true }, ct);
    }

    /// <summary>Un type de voie tape hors de la liste : le refus a montrer, null s'il y est (ou s'il est vide). RIG v2 l'acceptait ; une adresse de la V3 ne peut
    /// plus en porter un (FK_Adresse_TypeVoie), et sans ce controle l'agent ne verrait qu'une erreur technique.</summary>
    public static async Task<string?> TypeVoieInconnuAsync(GesteEnCours geste, string saisi, CancellationToken ct)
        => saisi.Trim() is { Length: > 0 } code && await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("TYPE_VOIE"), code, ct)
            ? $"« {code} » n'est pas un type de voie de la liste (R pour rue, AV pour avenue, BD pour boulevard)." : null;

    /// <summary>Un SIREN qui peut designer une personne : neuf chiffres, rien d'autre, et une cle juste (la regle de l'import, ReglesPersonnes.cs).</summary>
    private static bool SirenValide(string? siren) => siren is { Length: 9 } && siren != "000000000" && VraisemblanceDossier.SirenValide(siren);
}

using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.RechercheNationale;
using RigV3.Serveur.Socle.Comptes;

namespace RigV3.Serveur.Socle.RechercheNationale;

// ============================================================
// QUI VOIT QUOI : les regles de la recherche nationale, dans la base COMMUNE (plan-d1422f81, lot 4, 10/12/2026 ; table
// soc.VisibiliteRecherche, Base/migrations/SOC-023_visibilite_recherche.sql). Mode d'emploi : docs/recherche-nationale.md.
//
// Elles remplacent la configuration du lot 2 (RechercheNationale:Visibilite). Le greffe qui cherche voit :
//  - lui-meme, en entier, toujours (aucune ligne ne le regle) ;
//  - de chaque autre greffe, les types de fiche de sa ligne « qui cherche -> vu » ;
//  - rien d'un greffe sans ligne, ou dont la ligne n'a aucun type.
// Relues a chaque recherche, sans cache : une modification vaut des la recherche suivante, sans redemarrer le serveur.
//
// MODIFIER : un compte d'Amitel, ou un administrateur (qui en est un : Appelant.EstAdministrateur = Amitel ET marque) ;
// hypothese du chef du plan, a confirmer par l'utilisateur. Toutes les paires d'une saisie sont ecrites dans UNE transaction,
// chacune avec son auteur et sa date, et sa ligne au journal des gestes de la base commune (famille « visibilite », avant et
// apres) ; une paire deja reglee ainsi n'est pas reecrite.
// ============================================================

public sealed class VisibiliteGreffes(BaseRig commune)
{
    /// <summary>La famille du journal des gestes (soc.FamilleJournal, SOC-023).</summary>
    public const string Famille = "visibilite";

    /// <summary>La regle de <see cref="PeutModifier"/> en clair, pour le motif d'un refus et l'ecran en lecture seule.</summary>
    public const string QuiPeutModifier = "un compte d'Amitel ou un administrateur";

    /// <summary>Chaque type de fiche de l'index et sa colonne, dans l'ordre de <see cref="AnalyseurIndex.Types"/>.</summary>
    private static readonly (string Type, string Colonne)[] Colonnes =
    [
        (AnalyseurIndex.Entreprise, "Entreprise"), (AnalyseurIndex.Etablissement, "Etablissement"), (AnalyseurIndex.Dirigeant, "Dirigeant"),
        (AnalyseurIndex.Partie, "Partie"), (AnalyseurIndex.DossierJudiciaire, "DossierJudiciaire"),
    ];

    /// <summary>Les types par groupe, tels que l'ecran les coche : le RCS, puis les procedures. Chaque type de l'index y est une fois.</summary>
    public static readonly IReadOnlyList<FamilleTypes> Familles =
    [
        new("RCS", [AnalyseurIndex.Entreprise, AnalyseurIndex.Etablissement, AnalyseurIndex.Dirigeant]),
        new("Procédures", [AnalyseurIndex.DossierJudiciaire, AnalyseurIndex.Partie]),
    ];

    /// <summary>L'agent peut-il modifier les regles ? Amitel, administrateurs compris.</summary>
    public static bool PeutModifier(Appelant agent) => agent.EstAmitel;

    private static readonly string ListeColonnes = string.Join(", ", Colonnes.Select(c => c.Colonne));

    /// <summary>Toutes les regles, par greffe qui cherche puis greffe vu.</summary>
    public async Task<IReadOnlyList<RegleVisibilite>> ListerAsync(CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        return await LireAsync(cn, null, null, null, ct);
    }

    /// <summary>Ce que voit le greffe <paramref name="greffe"/> (nom dans l'index) : lui-meme en entier d'abord, puis chaque greffe
    /// que sa ligne lui ouvre pour au moins un type, dans l'ordre de leur nom ; un greffe vu pour tous les types l'est en entier.</summary>
    public async Task<IReadOnlyList<AnalyseurIndex.Visibilite>> PourAsync(string greffe, CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        var visibles = new List<AnalyseurIndex.Visibilite> { new(greffe) };
        foreach (var r in await LireAsync(cn, null, greffe, null, ct))
            if (r.Types.Count > 0)
                visibles.Add(new(r.Vu, r.Types.Count == AnalyseurIndex.Types.Count ? null : r.Types));
        return visibles;
    }

    /// <summary>Ecrit <paramref name="reglages"/> (deja verifies : noms en majuscules, paires distinctes, jamais son propre
    /// greffe, types connus) au nom de <paramref name="agent"/>, juge dans la base commune, en une transaction ; chaque paire
    /// changee a sa ligne au journal des gestes. Rend le nombre de paires changees.</summary>
    public async Task<int> ModifierAsync(Appelant agent, string? ecran, IReadOnlyList<ReglageVisibilite> reglages, CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var changees = 0;
        foreach (var r in reglages)
        {
            var avant = (await LireAsync(cn, tx, r.QuiCherche, r.Vu, ct)).SingleOrDefault();
            var types = Colonnes.Select(c => c.Type).Where(r.Types.Contains).ToList();
            if (avant is not null && avant.Types.SequenceEqual(types)) continue;

            var valeurs = string.Join(", ", Colonnes.Select(c => "@" + c.Colonne));
            var poses = string.Join(", ", Colonnes.Select(c => $"{c.Colonne} = @{c.Colonne}"));
            await using (var cmd = new SqlCommand(avant is null
                ? $"INSERT INTO soc.VisibiliteRecherche (QuiCherche, Vu, {ListeColonnes}, ModifiePar, ModifieLe) VALUES (@q, @v, {valeurs}, @par, SYSUTCDATETIME());"
                : $"UPDATE soc.VisibiliteRecherche SET {poses}, ModifiePar = @par, ModifieLe = SYSUTCDATETIME() WHERE QuiCherche = @q AND Vu = @v;",
                cn, tx))
            {
                cmd.Parameters.Add(new SqlParameter("@q", SqlDbType.NVarChar, 128) { Value = r.QuiCherche });
                cmd.Parameters.Add(new SqlParameter("@v", SqlDbType.NVarChar, 128) { Value = r.Vu });
                foreach (var (type, colonne) in Colonnes)
                    cmd.Parameters.Add(new SqlParameter("@" + colonne, SqlDbType.Bit) { Value = types.Contains(type) });
                cmd.Parameters.Add(new SqlParameter("@par", SqlDbType.NVarChar, 80) { Value = agent.NomAffiche.Length > 80 ? agent.NomAffiche[..80] : agent.NomAffiche });
                await cmd.ExecuteNonQueryAsync(ct);
            }
            // soc.Journal.IdObjet tient 40 caracteres : la paire y est quand elle y tient, l'objet la nomme toujours en entier.
            var paire = $"{r.QuiCherche}>{r.Vu}";
            await JournalGestes.EcrireAsync(cn, tx, agent, ecran, Famille, $"ce que {r.QuiCherche} voit de {r.Vu}",
                paire.Length <= 40 ? paire : null, avant is null ? "a cree" : "a modifie",
                avant is null ? null : new { types = avant.Types }, new { types }, ct);
            changees++;
        }
        await tx.CommitAsync(ct);
        return changees;
    }

    private static async Task<List<RegleVisibilite>> LireAsync(SqlConnection cn, SqlTransaction? tx, string? quiCherche, string? vu, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(
            $"SELECT QuiCherche, Vu, {ListeColonnes}, ModifiePar, ModifieLe FROM soc.VisibiliteRecherche" +
            (tx is null ? "" : " WITH (UPDLOCK, HOLDLOCK)") +
            " WHERE (@q IS NULL OR QuiCherche = @q) AND (@v IS NULL OR Vu = @v) ORDER BY QuiCherche, Vu;", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@q", SqlDbType.NVarChar, 128) { Value = (object?)quiCherche ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@v", SqlDbType.NVarChar, 128) { Value = (object?)vu ?? DBNull.Value });
        await using var lecteur = await cmd.ExecuteReaderAsync(ct);
        var regles = new List<RegleVisibilite>();
        while (await lecteur.ReadAsync(ct))
        {
            var types = Colonnes.Where((c, i) => lecteur.GetBoolean(2 + i)).Select(c => c.Type).ToList();
            regles.Add(new RegleVisibilite(lecteur.GetString(0), lecteur.GetString(1), types,
                lecteur.GetString(2 + Colonnes.Length), DateTime.SpecifyKind(lecteur.GetDateTime(3 + Colonnes.Length), DateTimeKind.Utc)));
        }
        return regles;
    }
}

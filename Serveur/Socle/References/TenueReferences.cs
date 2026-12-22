using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;

namespace RigV3.Serveur.Socle.References;

/// <summary>L'issue d'un geste sur une liste : ce que la route rend, et sa ligne du journal des gestes quand il est fait.</summary>
internal sealed record IssueReference(bool Fait, string Message, ValeurReference? Valeur = null, ListeRef? Liste = null, string? Code = null,
                                      string Verbe = "", object? Avant = null, object? Apres = null)
{
    public static IssueReference Refus(string message) => new(false, message);
}

/// <summary>
/// TENIR LES LISTES DE REFERENCE (TRA-022) ET CREER UN CODE JUDICIAIRE EN REPRENANT UN CODE EXISTANT (TRA-024), dans la transaction de la
/// route (<see cref="ModuleReferences"/>). Les regles et les messages de « Tables de reference » de RIG v2 (PROC_GTABREF), repris de
/// l'ecrivain V3 de cet ecran (Serveur/Socle/EcransGeneres/EcrivainTablesReference.cs, lot 14 du plan-676a4b19, retire avec l'ecran le
/// 03/12/2026 : git show 4beff5fb^:Serveur/Socle/EcransGeneres/EcrivainTablesReference.cs) :
///   - CREER (FactoryHelper.cs:66-109, « Nouvel enregistrement » d'un etat de PC seul ; PC_ETAT.CreateEtat : ouverture et cloture faux, MAJ
///     de la PC et « a sauver » vrais) : code exige, borne a sa longueur (DoVerifier, OPE_AFFICHE_SQLBASE_PC_ETAT.cs:205-215), jamais deja
///     porte (ult_ComboBox_Valeur_ChangementValeur, :169-203) ;
///   - MODIFIER le libelle et « utilisable en saisie » (le libelle d'un type de depot AJMJ et le regime des statistiques d'un etat : equipe
///     Amitel seule, OPE_AFFICHE_SQLBASE_PC_ETAT.cs:52-55) ; une liste commune a tous les greffes : equipe Amitel seule (CatalogueReferences) ;
///   - SUPPRIMER un etat de PC jamais cite (les cles etrangeres de RIG_DEV font echouer la suppression : « La suppression de
///     l'enregistrement courant a échoué. », OPE_TABLE_REF_BUTTONS_BAR._Delete, :506), ses collections liees d'abord ;
///   - DUPLIQUER un etat de PC (_Dupliquer, :335, 355-370 ; SQLBase_Handler_PC_Etat.Copie, :66-77) : tous ses champs sauf la cle, sans ses
///     collections (Copie ne parcourt que ListeChamps).
/// </summary>
internal static class TenueReferences
{
    public const string Ecran = "Listes de référence";

    /// <summary>OPE_TABLE_REF_BUTTONS_BAR._Delete, l. 506.</summary>
    public const string SuppressionEchouee = "La suppression de l'enregistrement courant a échoué.";

    public const string LibelleReserveAmitel = "Le libellé d'un type de dépôt AJMJ ne se modifie que par l'équipe Amitel : RIG v2 le montre en lecture seule.";

    public const string StatistiquesReserveesAmitel = "« Régime PC (statistiques) » ne se modifie que par l'équipe Amitel : RIG v2 le montre en lecture seule.";

    public const string RienAEnregistrer = "Rien à enregistrer : aucune valeur ne change.";

    public static string ListeAmitel(ListeRef l)
        => $"La liste « {l.Libelle} » est commune à tous les greffes : seule l'équipe Amitel la tient (RIG v2 ne l'ouvre dans aucun écran du greffe).";

    public static string Introuvable(ListeRef l, string code) => $"Code introuvable dans la liste « {l.Libelle} » du greffe ({code}).";

    public static string DejaPorte(string code)
        => $"Un enregistrement nommé {code} existe déjà. Il n'est pas possible de créer un nouvel enregistrement avec ce nom.";

    public static string CodeTropLong(int longueur) => $"Longueur champ \"Valeur\" trop grande ({longueur} max).";

    /// <summary>Les champs d'un etat de PC que sa copie reprend tels quels (RigBaseGreffe\GREFFE\PC_ETAT.cs, ListeChamps, hors cle, libelle
    /// et saisie).</summary>
    private static readonly string[] ChampsEtatCopies =
    [
        "R_PCETAT_OUVERTURE", "R_PCETAT_CLOTURE", "R_PCETAT_MODALITE_REGIME", "R_PCETAT_MODALITE_PA", "R_PCETAT_MODALITE_AJ",
        "R_PCETAT_REGIME_PC_STATS", "R_PCETAT_CODE_PROC", "R_PCETAT_RESOLUTION_PLAN", "R_PCETAT_MAJ_PC", "R_PCETAT_AUD_FUTURE",
        "R_PCETAT_CODE_CLOTURE", "R_PCETAT_CONVERSION_LJ", "R_PCETAT_EXTENSION", "R_PCETAT_ASAUVER",
    ];

    private static async Task<ValeurReference?> LireAsync(SqlConnection cn, SqlTransaction tx, ListeRef l, string code, CancellationToken ct)
        => (await ReferencesCommunes.ListeAsync(cn, tx, l.Nom, null, avecNonSaisissables: true, ct, code: code)).Valeurs.FirstOrDefault();

    private static string? VerifierLibelle(ListeRef l, string libelle)
        => libelle.Length == 0 ? ReferencesCommunes.Obligatoire("Libellé")
         : libelle.Length > l.LongueurLibelle ? $"« Libellé » : {l.LongueurLibelle} caractères au plus." : null;

    /// <summary>Un code neuf (creation ou copie) : exige, a sa longueur, jamais deja porte ; null s'il est bon.</summary>
    private static async Task<string?> VerifierCodeNeufAsync(SqlConnection cn, SqlTransaction tx, ListeRef l, string code, CancellationToken ct)
        => code.Length == 0 ? ReferencesCommunes.Obligatoire("Code")
         : code.Length > l.LongueurCode ? CodeTropLong(l.LongueurCode)
         : await LireAsync(cn, tx, l, code, ct) is not null ? DejaPorte(code) : null;

    /// <summary>La liste visee, reprise dans la base ; sinon le refus.</summary>
    private static async Task<(ListeRef? Liste, string? Refus)> ListeAsync(SqlConnection cn, SqlTransaction tx, string nom, CancellationToken ct)
    {
        if (CatalogueReferences.Trouver(nom) is not { } l) return (null, CatalogueReferences.Inconnue(nom));
        if ((await ReferencesCommunes.ColonnesAsync(cn, tx, l.Table, ct)).Count == 0) return (null, CatalogueReferences.NonReprise(l));
        return (l, null);
    }

    public static async Task<IssueReference> TenirAsync(SqlConnection cn, SqlTransaction tx, Appelant moi, DateTime maintenant, ValeurATenir q,
                                                        CancellationToken ct)
    {
        var (liste, refus) = await ListeAsync(cn, tx, q.Liste, ct);
        if (liste is not { } l) return IssueReference.Refus(refus!);
        if (l.Tenue == TenueListe.Amitel && !moi.EstAmitel) return IssueReference.Refus(ListeAmitel(l));
        var code = (q.Code ?? "").Trim();
        if (q.Creer) return await CreerAsync(cn, tx, l, code, q, ct);
        if (await LireAsync(cn, tx, l, code, ct) is not { } avant) return IssueReference.Refus(Introuvable(l, code));
        if (q.Supprimer) return await SupprimerAsync(cn, tx, l, avant, ct);

        var libelle = q.Libelle?.Trim() ?? avant.Libelle;
        var saisie = q.Saisissable ?? avant.Saisissable;
        var regime = q.RegimeStatistiques is null ? avant.RegimeStatistiques : q.RegimeStatistiques.Trim() is { Length: > 0 } r ? r : null;
        if (libelle != avant.Libelle && l.Tenue == TenueListe.ModificationSeule && !moi.EstAmitel) return IssueReference.Refus(LibelleReserveAmitel);
        if (q.RegimeStatistiques is not null && l.Nom != ListesReference.EtatsPc)
            return IssueReference.Refus($"« Régime PC (statistiques) » n'existe que pour un état de procédure collective, pas dans « {l.Libelle} ».");
        if (regime != avant.RegimeStatistiques && !moi.EstAmitel) return IssueReference.Refus(StatistiquesReserveesAmitel);
        if (VerifierLibelle(l, libelle) is { } mauvais) return IssueReference.Refus(mauvais);
        if (libelle == avant.Libelle && saisie == avant.Saisissable && regime == avant.RegimeStatistiques)
            return IssueReference.Refus(RienAEnregistrer);

        var colonnes = await ReferencesCommunes.ColonnesAsync(cn, tx, l.Table, ct);
        var poser = new List<string> { $"{l.LibelleEcran} = @l", $"{l.Saisie} = @s" };
        if (l.Nom == ListesReference.EtatsPc) poser.Add("R_PCETAT_REGIME_PC_STATS = @r");
        // L'historique de la valeur quand sa table le porte (SousOPE_HISTORIQUE de RIG v2 : date et auteur de la modification).
        if (colonnes.Contains(l.DateModif)) poser.Add($"{l.DateModif} = @quand");
        if (colonnes.Contains(l.AuteurModif)) poser.Add($"{l.AuteurModif} = @qui");
        await using (var cmd = new SqlCommand($"UPDATE v2.{l.Table} SET {string.Join(", ", poser)} WHERE {l.Valeur} = @c", cn, tx))
        {
            cmd.Parameters.AddWithValue("@l", libelle);
            cmd.Parameters.AddWithValue("@s", saisie);
            cmd.Parameters.AddWithValue("@r", (object?)regime ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@quand", maintenant);
            cmd.Parameters.AddWithValue("@qui", Borne(moi.NomAffiche, 50));
            cmd.Parameters.AddWithValue("@c", avant.Code);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var apres = await LireAsync(cn, tx, l, avant.Code, ct);
        return new IssueReference(true, $"{l.Libelle} {avant.Code} modifié : {libelle}{(saisie ? "" : " (non saisissable)")}.", apres, l, avant.Code,
                                  "a modifie", avant, apres);
    }

    private static string Borne(string texte, int longueur) => texte.Length <= longueur ? texte : texte[..longueur];

    private static async Task<IssueReference> CreerAsync(SqlConnection cn, SqlTransaction tx, ListeRef l, string code, ValeurATenir q, CancellationToken ct)
    {
        if (l.Tenue != TenueListe.Greffe)
            return IssueReference.Refus($"RIG v2 ne crée pas de valeur dans « {l.Libelle} » : la table s'ouvre sans « Nouvel enregistrement ».");
        if (await VerifierCodeNeufAsync(cn, tx, l, code, ct) is { } refusCode) return IssueReference.Refus(refusCode);
        var libelle = q.Libelle?.Trim() ?? "";
        if (VerifierLibelle(l, libelle) is { } refus) return IssueReference.Refus(refus);
        if (q.RegimeStatistiques is not null)
            return IssueReference.Refus("Un état se crée sans « Régime PC (statistiques) » (PC_ETAT.CreateEtat) : il se règle ensuite, par l'équipe Amitel.");
        // PC_ETAT.CreateEtat(valeur, libelle, "False", "False") : ouverture et cloture faux, MAJ_PC vrai ; les autres cases a leur defaut
        // (RigBaseGreffe\GREFFE\PC_ETAT.cs : resolution du plan, audience future, conversion LJ, extension faux ; a sauver vrai).
        await using (var cmd = new SqlCommand("""
            INSERT INTO v2.PC_ETAT (R_PCETAT_VALEUR, R_PCETAT_LIBELLE_ECRAN, R_PCETAT_OUVERTURE, R_PCETAT_CLOTURE, R_PCETAT_RESOLUTION_PLAN,
                                    R_PCETAT_MAJ_PC, R_PCETAT_AUD_FUTURE, R_PCETAT_CONVERSION_LJ, R_PCETAT_EXTENSION, R_PCETAT_ASAUVER,
                                    R_PCETAT_UTILISABLE_SAISIE)
            VALUES (@c, @l, 0, 0, 0, 1, 0, 0, 0, 1, @s)
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@c", code);
            cmd.Parameters.AddWithValue("@l", libelle);
            cmd.Parameters.AddWithValue("@s", q.Saisissable ?? true);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var cree = await LireAsync(cn, tx, l, code, ct);
        return new IssueReference(true, $"{l.Libelle} {code} créé : {libelle}.", cree, l, code, "a cree", null, cree);
    }

    /// <summary>Les citations qui font echouer la suppression d'un etat dans RIG v2 (cles etrangeres de RIG_DEV : PC_ETAT_HISTO.PETHT_PCETAT et
    /// PC_ETAT_SUIVANT.PETSV_APRES vers PC_ETAT).</summary>
    private static readonly (string Table, string Condition, string Quoi)[] CitationsEtat =
    [
        ("PC_ETAT_HISTO", "PETHT_PCETAT = @c", "dans l'historique des états de procédures collectives"),
        ("PC_ETAT_SUIVANT", "PETSV_APRES = @c AND PETSV_AVANT <> @c", "comme état suivant d'un autre état"),
    ];

    private static async Task<int> CompterAsync(SqlConnection cn, SqlTransaction tx, string table, string condition, string code, CancellationToken ct)
    {
        // Une table que la base du greffe n'a pas ne cite rien : la requete n'est pas lancee.
        if ((await ReferencesCommunes.ColonnesAsync(cn, tx, table, ct)).Count == 0) return 0;
        await using var cmd = new SqlCommand($"SELECT COUNT(*) FROM v2.{table} WHERE {condition}", cn, tx);
        cmd.Parameters.AddWithValue("@c", code);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static async Task<IssueReference> SupprimerAsync(SqlConnection cn, SqlTransaction tx, ListeRef l, ValeurReference avant, CancellationToken ct)
    {
        if (l.Tenue != TenueListe.Greffe)
            return IssueReference.Refus($"RIG v2 ne supprime pas de valeur de « {l.Libelle} » : la table s'ouvre sans « Supprimer ».");
        foreach (var (table, condition, quoi) in CitationsEtat)
            if (await CompterAsync(cn, tx, table, condition, avant.Code, ct) is var n and > 0)
                return IssueReference.Refus($"{SuppressionEchouee} Le code {avant.Code} est utilisé {quoi} ({n.ToString(CultureInfo.InvariantCulture)} ligne(s) {table}).");
        // Ses collections liees d'abord (etats suivants, decisions, saisie : OPE_AFFICHE_TABLE_REF_PC_ETAT.cs:34 ; SQLBase_Handler.Delete(true)).
        var liees = new List<string>();
        foreach (var (table, colonne) in new[] { ("PC_ETAT_SUIVANT", "PETSV_AVANT"), ("PC_ETAT_DJ_EP", "PETDJ_ETAT"), ("PC_ETAT_SAISIE", "PETSA_ETAT") })
        {
            if (await CompterAsync(cn, tx, table, $"{colonne} = @c", avant.Code, ct) == 0) continue;
            await using var cmd = new SqlCommand($"DELETE FROM v2.{table} WHERE {colonne} = @c", cn, tx);
            cmd.Parameters.AddWithValue("@c", avant.Code);
            liees.Add($"{(await cmd.ExecuteNonQueryAsync(ct)).ToString(CultureInfo.InvariantCulture)} × {table}");
        }
        await using (var cmd = new SqlCommand($"DELETE FROM v2.{l.Table} WHERE {l.Valeur} = @c", cn, tx))
        {
            cmd.Parameters.AddWithValue("@c", avant.Code);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        return new IssueReference(true, $"{l.Libelle} {avant.Code} supprimé{(liees.Count > 0 ? $", avec {string.Join(", ", liees)}" : "")}.", null, l,
                                  avant.Code, "a supprime", new { Valeur = avant, Liees = liees }, null);
    }

    /// <summary>TRA-024 : <paramref name="q"/>.Code, copie de <paramref name="q"/>.Source.</summary>
    public static async Task<IssueReference> DupliquerAsync(SqlConnection cn, SqlTransaction tx, CodeADupliquer q, CancellationToken ct)
    {
        var (liste, refus) = await ListeAsync(cn, tx, q.Liste, ct);
        if (liste is not { } l) return IssueReference.Refus(refus!);
        if (l.Nom != ListesReference.EtatsPc)
            return IssueReference.Refus($"RIG v2 ne duplique pas une valeur de « {l.Libelle} » : seul un code judiciaire (état de la procédure collective) se copie.");
        var source = (q.Source ?? "").Trim();
        if (await LireAsync(cn, tx, l, source, ct) is not { } copiee) return IssueReference.Refus(Introuvable(l, source));
        var code = (q.Code ?? "").Trim();
        if (await VerifierCodeNeufAsync(cn, tx, l, code, ct) is { } refusCode) return IssueReference.Refus(refusCode);
        var libelle = q.Libelle?.Trim() is { Length: > 0 } saisi ? saisi : copiee.Libelle;
        if (VerifierLibelle(l, libelle) is { } mauvais) return IssueReference.Refus(mauvais);
        var colonnes = await ReferencesCommunes.ColonnesAsync(cn, tx, l.Table, ct);
        var champs = string.Join("", ChampsEtatCopies.Where(colonnes.Contains).Select(c => $", {c}"));
        await using (var cmd = new SqlCommand($"""
            INSERT INTO v2.PC_ETAT (R_PCETAT_VALEUR, R_PCETAT_LIBELLE_ECRAN, R_PCETAT_UTILISABLE_SAISIE{champs})
            SELECT @c, @l, R_PCETAT_UTILISABLE_SAISIE{champs} FROM v2.PC_ETAT WHERE R_PCETAT_VALEUR = @source
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@c", code);
            cmd.Parameters.AddWithValue("@l", libelle);
            cmd.Parameters.AddWithValue("@source", copiee.Code);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var cree = await LireAsync(cn, tx, l, code, ct);
        return new IssueReference(true, $"{l.Libelle} {code} créé, copie de {copiee.Code} : {libelle}.", cree, l, code, "a cree", null,
                                  new { Valeur = cree, Copie = copiee.Code });
    }
}

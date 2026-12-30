using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.EntreeRepertoire;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Créanciers répertoriés » (PROC_CREANREP) : CREER et CORRIGER une entree du repertoire (rcs.Repertoire). Lot 6 du plan-502d009e, 30/12/2026.
///
/// SOURCE : Inscriptions\PROC_CREANREP\OPE_CREANREP.cs (PROC_CREANREP cree, XCREANREP modifie). Ses controles, a leur message :
///   - abrege, designation, adresse obligatoires, et la civilite d'une personne physique (MetierObligatoire, OPE_CREANREP.Designer.cs) ;
///   - l'abrege pris par un autre creancier, meme desactive, sans la casse et seulement s'il change (:128-139) : les 55 doublons repris restent corrigeables ;
///   - 128 caracteres de designation (:82-84) ;
///   - le nom connu pour ce SIREN commence autrement (:140-170) : un AVERTISSEMENT, qui n'empeche pas d'enregistrer. RIG v2 interrogeait Infogreffe ; ici, le nom que le greffe a deja.
/// EN PLUS de RIG v2, parce que la base V3 ne garde qu'une valeur juste : le SIREN (sa cle), et chaque code (civilite, forme, greffe, voie, pays) dans sa liste.
///
/// UNE CORRECTION NE TOUCHE AUCUNE INSCRIPTION : un nom ou une adresse corriges font une identite de plus (PersonnesRcs.ChangerAsync), que l'entree seule vise. La personne reste la
/// meme, donc ses inscriptions restent comptees. « Vérifier » rend l'avertissement et ce que le greffe sait de ce SIREN, sans rien ecrire.
/// </summary>
internal sealed class EcrivainCreanciersRepertories : IEcrivainEcran
{
    public string Procedure => "PROC_CREANREP";
    public string Ecran => "Créanciers répertoriés";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier];

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Ajouter => EnregistrerAsync(geste, null, ct),
        TypeGeste.Modifier when geste.Demande.Ids is [var id] && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var cle) => EnregistrerAsync(geste, cle, ct),
        TypeGeste.Modifier => Task.FromResult(IssueGeste.Refuser("Un seul créancier se corrige à la fois.")),
        var t => Task.FromResult(IssueGeste.Refuser($"Geste {t} : un créancier répertorié se crée ou se corrige ; il se désactive, il ne se supprime pas.")),
    };

    /// <summary>L'entree a corriger : ses champs, son identite, sa personne et si celle-ci est une entreprise du greffe.</summary>
    private sealed record Connue(int Id, Dictionary<string, string> Valeurs, int Identite, int Personne, bool EstEntreprise);

    private static async Task<Connue?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT {Colonnes} FROM {LecteurCreanciersRepertories.De} WHERE e.Id = @id AND e.Usage = N'Creancier'", ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? new(id, Lire(r), (int)r["IdIdentite"], (int)r["IdPersonne"], r["EstEntreprise"] is true) : null;
    }

    private static async Task<IssueGeste> EnregistrerAsync(GesteEnCours geste, int? id, CancellationToken ct)
    {
        Connue? connue = null;
        if (id is { } cle && (connue = await LireAsync(geste, cle, ct)) is null) return IssueGeste.Refuser("Ce créancier n'est plus au répertoire : rouvrez la liste.");
        var avant = connue?.Valeurs ?? Champs.ToDictionary(c => c.Libelle, _ => "");
        var v = Champs.ToDictionary(c => c.Libelle, c => Propre(c.Libelle, geste.Valeur(c.Section, c.Libelle)) ?? avant[c.Libelle]);
        if (v[TypeCreancier].Length == 0) v[TypeCreancier] = Morale;
        if (connue is null && v[Pays].Length == 0) v[Pays] = "FRA";
        var physique = v[TypeCreancier] == Physique;
        // OPE_CREANREP.cs, _RefreshAffichage : une societe n'a ni civilite, ni prenoms, ni nom d'usage ; une personne physique n'a pas de forme juridique.
        foreach (var champ in physique ? new[] { Forme } : [Civilite, Prenoms, NomUsage]) v[champ] = "";
        var changes = Champs.Where(c => v[c.Libelle] != avant[c.Libelle]).Select(c => c.Libelle).ToHashSet();
        if (connue is not null && changes.Count == 0) return IssueGeste.Refuser("Rien n'a changé : le créancier garde ses valeurs.");

        var deLaBase = await SelonLeGreffeAsync(geste, v[Siren], connue?.Personne, ct);
        if (await ErreursAsync(geste, v, changes, connue, ct) is { Count: > 0 } erreurs)
            return IssueGeste.Refuser([.. erreurs]) is IssueGeste.Refus refus ? refus with { Propositions = Proposables(deLaBase, v) } : throw new InvalidOperationException();
        var avertissement = changes.Contains(Siren) || changes.Contains(Designation) ? Avertissement(v, deLaBase) : null;
        if (geste.Demande.Verifier)
        {
            foreach (var (champ, valeur) in Proposables(deLaBase, v)) geste.Proposer(champ.Split(" › ")[0], champ.Split(" › ")[1], valeur);
            if (avertissement is not null) geste.Calculer(avertissement);
        }

        var numero = await EcrireAsync(geste, connue, v, changes, ct);
        var cleEcrite = numero.ToString(CultureInfo.InvariantCulture);
        var fait = connue is null ? $"Créancier {v[Abrege]} ajouté au répertoire."
            : changes.SetEquals([Desactive]) ? v[Desactive] == "oui" ? $"Créancier {v[Abrege]} désactivé : il n'est plus proposé à la saisie, ses inscriptions restent lisibles." : $"Créancier {v[Abrege]} réactivé : il est de nouveau proposé à la saisie."
            : $"Créancier {v[Abrege]} corrigé.";
        var issue = (IssueGeste.Fait)IssueGeste.Ecrit(avertissement is null ? fait : $"{fait} {avertissement}", [cleEcrite],
            new TraceGeste("reglage", $"le créancier répertorié {v[Abrege]}", cleEcrite, connue is null ? "a cree" : "a modifie",
                connue is null ? null : changes.ToDictionary(c => c, c => avant[c]), v.Where(x => changes.Contains(x.Key) && (connue is not null || x.Value.Length > 0)).ToDictionary()));
        return issue with { Avertissement = avertissement is not null };
    }

    /// <summary>La valeur telle qu'elle s'ecrit : un SIREN sans ses blancs, le code du greffe sans son nom, une ville en majuscules.</summary>
    private static string? Propre(string libelle, string? saisie) => saisie?.Trim() is not { } s ? null : libelle switch
    {
        Siren => s.Replace(" ", "", StringComparison.Ordinal),
        VilleRcs => EcrivainInscriptionsEndettement.CodeVille(s),
        Ville => s.ToUpperInvariant(),
        Civilite or Forme or TypeVoie or Pays => s.ToUpperInvariant(),
        Desactive => FormeLigne.Case(CriteresConsultation.OuiNon(s)),
        _ => s,
    };

    // ------------------------------------------------------------------------------------------------ Les controles

    /// <summary>Tous les champs a corriger d'un coup. Une valeur reprise de RIG v2 et que l'agent ne touche pas n'est pas redemandee.</summary>
    private static async Task<List<ChampEnErreur>> ErreursAsync(GesteEnCours geste, Dictionary<string, string> v, HashSet<string> changes, Connue? connue, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var section = Champs.ToDictionary(c => c.Libelle, c => c.Section);
        void Rouge(string champ, string? message) { if (message is not null) erreurs.Add(IssueGeste.Champ(section[champ], champ, message)); }
        bool AControler(string champ) => connue is null || changes.Contains(champ);

        foreach (var champ in new[] { Abrege, Designation, Voie, Ville })
            if (AControler(champ) && v[champ].Length == 0) Rouge(champ, CreationV2.Obligatoire(champ == Designation && v[TypeCreancier] == Physique ? "Nom" : champ));   // l'ecran appelle « Nom » la designation d'une personne physique
        if (v[TypeCreancier] is not (Morale or Physique)) Rouge(TypeCreancier, $"« {TypeCreancier} » : {Morale.ToLowerInvariant()} ou {Physique.ToLowerInvariant()}.");
        if (v[TypeCreancier] == Physique && v[Civilite].Length == 0 && (AControler(TypeCreancier) || AControler(Civilite))) Rouge(Civilite, CreationV2.Obligatoire(Civilite));
        foreach (var c in Champs.Where(c => changes.Contains(c.Libelle) && c.Libelle is not (TypeCreancier or Desactive or Siren) && v[c.Libelle].Length > c.Longueur))
            Rouge(c.Libelle, c.Libelle == Designation ? v[TypeCreancier] == Physique ? "Le nom du créancier est trop long. Un maximum de 128 caractères est accepté." : "La désignation du créancier est trop longue. Un maximum de 128 caractères est accepté."
                : $"« {c.Libelle} » : {c.Longueur.ToString(CultureInfo.InvariantCulture)} caractères au plus.");
        if (changes.Contains(Siren) && v[Siren].Length > 0 && !PersonnesRcs.SirenValide(v[Siren])) Rouge(Siren, "Numéro de Siren invalide.");
        if (changes.Contains(Civilite) && v[Civilite].Length > 0)
            Rouge(Civilite, v[Civilite] is CiviliteMorale or CiviliteInconnue ? $"« {v[Civilite]} » n'est pas la civilité d'une personne physique." : await PersonnesRcs.CiviliteInconnueAsync(geste, v[Civilite], ct));
        if (changes.Contains(Forme) && v[Forme].Length > 0 && await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("FORME_JURIDIQUE_UTI"), v[Forme], ct))
            Rouge(Forme, $"« {v[Forme]} » n'est pas une forme juridique de la liste.");
        if (changes.Contains(VilleRcs) && v[VilleRcs].Length > 0 && !await ExisteAsync(geste, "SELECT COUNT(*) FROM ref.Greffe WHERE RTRIM(Code) = @v AND EstActif = 1", v[VilleRcs], 0, ct))
            Rouge(VilleRcs, $"« {v[VilleRcs]} » n'est pas un greffe de la liste.");
        if (changes.Contains(TypeVoie)) Rouge(TypeVoie, await PersonnesRcs.TypeVoieInconnuAsync(geste, v[TypeVoie], ct));
        if (changes.Contains(Pays)) Rouge(Pays, await PersonnesRcs.PaysInconnuAsync(geste, v[Pays], ct));
        // Sous verrou jusqu'a la fin du geste : deux agents ne prennent pas le meme abrege. Aucun index unique ne le ferait, les doublons de RIG v2 sont repris (RCS-218).
        if (v[Abrege].Length > 0 && !string.Equals(v[Abrege], connue?.Valeurs[Abrege], StringComparison.OrdinalIgnoreCase)
            && await ExisteAsync(geste, "SELECT COUNT(*) FROM rcs.Repertoire WITH (UPDLOCK, HOLDLOCK) WHERE Usage = N'Creancier' AND UPPER(Abrege) = UPPER(@v) AND Id <> @id", v[Abrege], connue?.Id ?? 0, ct))
            Rouge(Abrege, $"Le code abrégé {v[Abrege]} est déjà utilisé. Merci de saisir une valeur différente.");
        return erreurs;
    }

    private static async Task<bool> ExisteAsync(GesteEnCours geste, string sql, string valeur, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur), new SqlParameter("@id", id));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }

    // ------------------------------------------------------------------------------------------------ Ce que le greffe sait de ce SIREN

    /// <summary>Le nom courant, la forme et l'adresse de la personne qui porte ce SIREN au greffe ; vide : personne d'autre que le creancier lui-meme. Aucun appel hors du greffe.</summary>
    private static async Task<Dictionary<string, string>> SelonLeGreffeAsync(GesteEnCours geste, string siren, int? personne, CancellationToken ct)
    {
        if (!PersonnesRcs.SirenValide(siren)) return [];
        var repris = Champs.Where(c => c.Libelle == Forme || c.Section == SectionAdresse).ToArray();
        await using var r = await geste.LireAsync($"""
            SELECT COALESCE(NULLIF(RTRIM(i.Denomination), ''), i.Patronyme) AS Nom, {string.Join(", ", repris.Select((c, k) => $"{c.Colonne} AS c{k}"))}
            FROM rcs.Personne AS p JOIN rcs.Identite AS i ON i.IdPersonne = p.Id AND i.EstCourante = 1 LEFT JOIN rcs.Adresse AS a ON a.Id = i.IdAdresse
            WHERE p.Siren = @s AND (p.Id <> @p OR p.EstEntreprise = 1)
            """, ct, new SqlParameter("@s", siren), new SqlParameter("@p", personne ?? 0));
        if (!await r.ReadAsync(ct)) return [];
        var lu = repris.Select((c, k) => (c.Libelle, Texte: FormeLigne.Texte(r, $"c{k}"))).ToDictionary(c => c.Libelle, c => c.Texte);
        lu[Designation] = FormeLigne.Texte(r, "Nom");
        return lu;
    }

    /// <summary>Ce qui remplit un champ vide, par « Section › Libellé ». L'adresse va entiere ou pas du tout : la rue de l'un et la ville de l'autre n'en font pas une.</summary>
    private static Dictionary<string, string> Proposables(Dictionary<string, string> deLaBase, Dictionary<string, string> v)
    {
        var adresseVide = v[Voie].Length == 0 && v[Ville].Length == 0;
        return Champs.Where(c => deLaBase.GetValueOrDefault(c.Libelle) is { Length: > 0 } && (c.Section == SectionAdresse ? adresseVide : v[c.Libelle].Length == 0) && !(c.Libelle == Forme && v[TypeCreancier] == Physique))
                     .ToDictionary(c => GesteEcran.Cle(c.Section, c.Libelle), c => deLaBase[c.Libelle]);
    }

    /// <summary>OPE_CREANREP.cs:140-170 : le premier mot du nom saisi et celui du nom connu different.</summary>
    private static string? Avertissement(Dictionary<string, string> v, Dictionary<string, string> deLaBase)
    {
        static string PremierMot(string nom) => nom.Trim().ToUpperInvariant().Split(' ', 2)[0];
        return deLaBase.GetValueOrDefault(Designation) is not { Length: > 0 } connu || PremierMot(connu) == PremierMot(v[Designation]) ? null
            : $"{(v[TypeCreancier] == Physique ? "Le nom saisi semble différent de celui" : "La désignation saisie semble différente de celle")} que le greffe connaît pour le SIREN {FormeLigne.Siren(v[Siren])} : {connu}.";
    }

    // ------------------------------------------------------------------------------------------------ L'ecriture

    private static async Task<int> EcrireAsync(GesteEnCours geste, Connue? connue, Dictionary<string, string> v, HashSet<string> changes, CancellationToken ct)
    {
        var nature = v[TypeCreancier] == Physique ? PersonnesRcs.Physique : PersonnesRcs.Morale;
        var nom = Champs.Where(c => c.Colonne.StartsWith("i.", StringComparison.Ordinal) && (connue is null || changes.Contains(c.Libelle))).ToDictionary(c => c.Colonne[2..], c => Vide(v[c.Libelle]));
        if (connue is null || changes.Contains(TypeCreancier)) nom["Civilite"] = nature == PersonnesRcs.Physique ? v[Civilite] : CiviliteMorale;
        if (Champs.Any(c => c.Section == SectionAdresse && changes.Contains(c.Libelle)))
            nom["IdAdresse"] = await geste.InsererAsync("rcs.Adresse", "Id", Champs.Where(c => c.Section == SectionAdresse).ToDictionary(c => c.Colonne[2..], c => Vide(v[c.Libelle])), ct);
        if (connue is null)
        {
            var neuve = await PersonnesRcs.CreerAsync(geste, nature, nom, ct, entreprise: false);
            return await geste.InsererAsync("rcs.Repertoire", "Id", new Dictionary<string, object?>
            {
                ["Usage"] = "Creancier", ["Abrege"] = v[Abrege], ["IdIdentite"] = neuve, ["CodeGreffe"] = Vide(v[VilleRcs]), ["EstActif"] = v[Desactive] != "oui",
            }, ct);
        }
        var identite = nom.Count == 0 ? connue.Identite : await CorrigerNomAsync(geste, connue, nature, nom, v, changes, ct);
        await geste.EcrireAsync("UPDATE rcs.Repertoire SET Abrege = @a, IdIdentite = @i, CodeGreffe = @g, EstActif = @actif WHERE Id = @id", ct, new SqlParameter("@a", v[Abrege]), new SqlParameter("@i", identite),
            new SqlParameter("@g", Vide(v[VilleRcs]) ?? DBNull.Value), new SqlParameter("@actif", v[Desactive] != "oui"), new SqlParameter("@id", connue.Id));
        return connue.Id;
    }

    /// <summary>Son nom ou son adresse changent. Une entree qui partage la personne d'une entreprise du greffe et prend un autre SIREN la quitte : c'est quelqu'un d'autre.</summary>
    private static async Task<int> CorrigerNomAsync(GesteEnCours geste, Connue connue, string nature, Dictionary<string, object?> nom, Dictionary<string, string> v, HashSet<string> changes, CancellationToken ct)
    {
        if (connue.EstEntreprise && changes.Contains(Siren))
        {
            foreach (var c in Champs.Where(c => c.Colonne.StartsWith("i.", StringComparison.Ordinal))) nom.TryAdd(c.Colonne[2..], Vide(v[c.Libelle]));
            if (nature == PersonnesRcs.Morale) nom["Civilite"] = CiviliteMorale;
            if (!nom.ContainsKey("IdAdresse"))
                await using (var r = await geste.LireAsync("SELECT IdAdresse FROM rcs.Identite WHERE Id = @i AND IdAdresse IS NOT NULL", ct, new SqlParameter("@i", connue.Identite)))
                    if (await r.ReadAsync(ct)) nom["IdAdresse"] = r.GetInt32(0);
            return await PersonnesRcs.CreerAsync(geste, nature, nom, ct, entreprise: false);
        }
        var identite = await PersonnesRcs.ChangerAsync(geste, connue.Identite, nom, ct, courante: null);
        if (changes.Contains(TypeCreancier))
            await geste.EcrireAsync("UPDATE rcs.Personne SET Nature = @n WHERE Id = @p AND EstEntreprise = 0", ct, new SqlParameter("@n", nature), new SqlParameter("@p", connue.Personne));
        // Son SIREN suit, s'il est libre : une personne ne porte que le sien, et un SIREN n'a qu'une personne (UX_Personne_Siren).
        if (changes.Contains(Siren))
            await geste.EcrireAsync("""
                UPDATE rcs.Personne SET Siren = CASE WHEN @s IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Personne AS q WHERE q.Siren = @s AND q.Id <> @p) THEN @s END
                WHERE Id = @p AND EstEntreprise = 0
                """, ct, new SqlParameter("@s", System.Data.SqlDbType.NVarChar, 9) { Value = Vide(v[Siren]) ?? DBNull.Value }, new SqlParameter("@p", connue.Personne));
        return identite;
    }

    private static object? Vide(string valeur) => valeur.Length == 0 ? null : valeur;
}

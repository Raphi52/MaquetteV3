using RigV3.Contrats.Socle;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Qui voit quoi » (PROC_VISIBILITE_RECHERCHE, Pont/EcranVisibiliteRecherche.cs), écran NEUF de la V3 (plan-d1422f81, lot 4) : ce
/// que chaque greffe voit des autres dans la recherche « Dans tous les greffes ». Le détail des règles (sans réglage soi seul, l'effet
/// sur la recherche, 400, 503) est prouvé par tests/VisibiliteRechercheCheck ; ici, le parcours.
///
/// LES DONNÉES : la grille vient de la BASE COMMUNE (soc.VisibiliteRecherche, SOC-023) et ses greffes de l'index de la recherche
/// (OpenSearch, rig-national) : sans index joignable, la ligne reste rouge et le dit (« erreur », 503 du serveur).
/// LE GESTE : cocher « Procédures » d'une paire « qui cherche → vu » (ModifierAsync, comme un clic dans la case), au nom d'un compte
/// d'Amitel. Relu : la grille rendue par le pont, la ligne de la base commune (procédures cochées, RCS inchangé, auteur), et UNE ligne
/// de plus au journal des gestes (famille « visibilite », l'agent, la paire, les types après). Jumeau refusé, joué d'abord : la même
/// saisie par un agent ni d'Amitel ni administrateur, refus qui le nomme, rien d'écrit (base et journal inchangés).
/// La base commune est celle, jetable, du banc des jeux : la règle posée n'est pas retirée.
/// </summary>
public sealed class SondeVisibiliteRecherche : ISondeEcran
{
    private const string Amitel = "sonde.visibilite";
    private const string Agent = "sonde.visib.agent";

    public string Code => EcranVisibiliteRecherche.Code;

    /// <summary>Les deux comptes de la sonde, dans la base COMMUNE (où /recherche/visibilite juge l'agent) : admis (un rôle, un service).</summary>
    private static string Comptes => $"""
        IF NOT EXISTS (SELECT 1 FROM soc.Role WHERE Nom = 'SONDE_VIS') INSERT INTO soc.Role (Nom, Libelle) VALUES ('SONDE_VIS', 'Sonde Qui voit quoi');
        INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
        SELECT TOP 1 '{Amitel}', 'VISIBILITE', 'Amitel', 'SVISAM', 'M.', s.CodeGreffe, s.Id, 0, 1, 0 FROM soc.Service s
        WHERE NOT EXISTS (SELECT 1 FROM soc.Compte x WHERE x.CompteWindows = '{Amitel}') ORDER BY s.Id;
        INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
        SELECT TOP 1 '{Agent}', 'VISIBILITE', 'Agent', 'SVISAG', 'M.', s.CodeGreffe, s.Id, 0, 0, 0 FROM soc.Service s
        WHERE NOT EXISTS (SELECT 1 FROM soc.Compte x WHERE x.CompteWindows = '{Agent}') ORDER BY s.Id;
        INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'SONDE_VIS' FROM soc.Compte
        WHERE CompteWindows IN ('{Amitel}', '{Agent}') AND Id NOT IN (SELECT IdCompte FROM soc.CompteRole WHERE Role = 'SONDE_VIS');
        SELECT COUNT(*) FROM soc.Compte WHERE CompteWindows IN ('{Amitel}', '{Agent}');
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        if (await c.Commune(Comptes) != "2") return new(false, false, "les deux comptes de la sonde ne se créent pas dans la base commune (aucun soc.Service ?)");
        var amitel = c.ClientDe(Amitel);

        var lue = await EcranVisibiliteRecherche.LireAsync(amitel);
        if (lue is not { Mode: EcranVisibiliteRecherche.Serveur, Matrice: { } grille })
            return new(false, false, $"la grille ne se lit pas : {lue.Mode} « {lue.Message} »");
        var procedures = grille.Familles.FirstOrDefault(f => f.Nom == "Procédures")?.Types ?? [];
        if (procedures.Count == 0) return new(false, false, $"la grille n'a pas de groupe « Procédures » ({string.Join(", ", grille.Familles.Select(f => f.Nom))})");

        // Une paire de deux greffes de l'index dont les procédures ne sont pas encore toutes cochées.
        var paire = (from q in grille.Greffes
                     from v in grille.Greffes
                     where q != v
                     let types = TypesDe(grille, q, v)
                     where !procedures.All(types.Contains)
                     select (Q: q, V: v, Types: types)).FirstOrDefault();
        if (paire.Q is null) return new(false, false, $"aucune paire à régler parmi les greffes de l'index ({string.Join(", ", grille.Greffes)}) : il en faut deux");
        var (qui, vu) = (paire.Q, paire.V);
        ReglageVisibilite[] saisie = [new(qui, vu, [.. paire.Types.Union(procedures)])];
        var baseAvant = await Ligne(c, qui, vu);
        var journalAvant = await c.Commune("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'visibilite'");

        // Jumeau refusé : la même saisie par un agent ni d'Amitel ni administrateur ; le serveur le nomme, rien n'est écrit.
        var refusee = await EcranVisibiliteRecherche.ModifierAsync(c.ClientDe(Agent), saisie);
        var baseRefus = await Ligne(c, qui, vu);
        var journalRefus = await c.Commune("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'visibilite'");
        if (refusee.Refus?.Contains(Agent) != true || baseRefus != baseAvant || journalRefus != journalAvant)
            return new(false, false, $"jumeau : {Agent} coche Procédures {qui} → {vu} : refus « {refusee.Refus} » ({refusee.Mode}), " +
                                     $"base {baseAvant} → {baseRefus}, journal {journalAvant} → {journalRefus}");

        var faite = await EcranVisibiliteRecherche.ModifierAsync(amitel, saisie);
        if (faite is not { Mode: EcranVisibiliteRecherche.Serveur, Refus: null, Matrice: { } apres })
            return new(false, false, $"cocher Procédures {qui} → {vu} : {faite.Mode} « {faite.Refus ?? faite.Message} »");

        var relue = TypesDe(apres, qui, vu);
        var enBase = await Ligne(c, qui, vu);
        var rcsAvant = baseAvant == Aucune ? "000" : baseAvant[..3];
        var idAmitel = await c.Commune($"SELECT Id FROM soc.Compte WHERE CompteWindows = '{Amitel}'");
        var journal = await c.Commune("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'visibilite'");
        var derniere = await c.Commune("SELECT TOP 1 CONCAT(IdAgent, '|', Ecran, '|', IdObjet, '|', Apres) FROM soc.Journal WHERE Famille = 'visibilite' ORDER BY Id DESC");
        var ecrites = procedures.All(relue.Contains) && enBase.StartsWith($"{rcsAvant}|11|", StringComparison.Ordinal)
                      && int.Parse(journal) == int.Parse(journalAvant) + 1
                      && derniere.StartsWith($"{idAmitel}|{EcranVisibiliteRecherche.NomEcran}|{qui}>{vu}|", StringComparison.Ordinal)
                      && procedures.All(p => derniere.Contains($"\"{p}\"", StringComparison.Ordinal));
        return ecrites
            ? new(true, true, $"Procédures cochées pour {qui} → {vu} au nom de {Amitel}, relu : la grille du pont, la base commune " +
                              $"(RCS|Procédures|auteur {enBase}), une ligne de plus au journal ({derniere}). Refusé : {Agent} « {refusee.Refus} », rien d'écrit")
            : new(true, false, $"Procédures cochées pour {qui} → {vu}, mais relu : grille [{string.Join(", ", relue)}], base {baseAvant} → {enBase}, " +
                               $"journal {journalAvant} → {journal}, dernière ligne {derniere}");
    }

    private const string Aucune = "(aucune)";

    private static IReadOnlyList<string> TypesDe(MatriceVisibilite m, string qui, string vu)
        => m.Regles.FirstOrDefault(r => r.QuiCherche == qui && r.Vu == vu)?.Types ?? [];

    /// <summary>La ligne de la paire dans la base commune : « RCS|Procédures|auteur » (bits Entreprise Etablissement Dirigeant, puis Partie
    /// DossierJudiciaire), ou <see cref="Aucune"/>.</summary>
    private static Task<string> Ligne(ContexteSonde c, string qui, string vu)
        => c.Commune($"""
            SELECT COALESCE((SELECT CONCAT(Entreprise, Etablissement, Dirigeant, '|', Partie, DossierJudiciaire, '|', ModifiePar)
                             FROM soc.VisibiliteRecherche WHERE QuiCherche = '{qui.Replace("'", "''")}' AND Vu = '{vu.Replace("'", "''")}'), '{Aucune}')
            """);
}

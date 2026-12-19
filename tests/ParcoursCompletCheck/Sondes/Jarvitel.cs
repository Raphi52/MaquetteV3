using System.Text.Json;
using RigV3.Contrats.Jarvitel;
using RigV3.Contrats.Socle;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

// L'exploitation est une racine hors du menu des greffes. JarvitelDecisionsCheck joue cette
// sonde avec le compte commun sur son pilote isolé. Ne jamais trancher le premier dossier venu.
public sealed class Jarvitel : ISondeEcran
{
    public string Code => "JARVITEL";
    public const string Cas = "Sonde Jarvitel · choix du séparateur sur la copie jetable.";
    public Task<PreuveSonde> GesteAsync(ContexteSonde c) => JouerAsync(c.Client);

    public static async Task<PreuveSonde> JouerAsync(ClientServeur client)
    {
        var vue = await EcranJarvitel.LireAsync(client);
        var cible = vue.Interventions.SingleOrDefault(d => d.Etat == EtatJarvitel.ADecider &&
            d.Origine == OrigineJarvitel.Detection && d.Carnet[0].Motif == Cas);
        if (vue.Mode != "serveur" || cible is null) return new(false, false, vue.Message ?? "Cas de sonde absent.");
        const string texte = "Conserver le point-virgule.";
        var geste = await EcranJarvitel.DeciderAsync(client,
            new(cible.Suivi, cible.Revision, DecisionJarvitel.Trancher, texte));
        if (geste.Mode != "serveur") return new(false, false, geste.Message ?? "Décision refusée.");
        var relue = await EcranJarvitel.LireAsync(client);
        var relu = relue.Mode == "serveur" && relue.Interventions.Any(d => d.Suivi == cible.Suivi &&
            d.Revision == cible.Revision + 1 && d.Etat == EtatJarvitel.Attente &&
            d.Carnet[^1] is { Action: DecisionJarvitel.Trancher, Motif: texte });
        return new(true, relu, relu ? $"Décision relue au même suivi {cible.Suivi}." : "Reprise non relue.");
    }
}

/// <summary>
/// LES MAINS DE JARVITEL, SANS AUTOWIN (lot 4 du plan « Jarvitel agit dans RIG », 18/12/2026) : le parcours « traite les commandes web du
/// jour » tel qu'Autowin le joue, moins Autowin. Le coeur des mains de l'application (Pont/PorteJarvitel.cs) s'ouvre dans ce banc, sur le
/// serveur en mémoire et au nom de l'agent du banc ; chaque commande lui est remise telle que le serveur la remet pour
/// <c>node Outils/Jarvitel/rig.mjs agir commandes-web-traiter</c> (plan-9741df71, lot 4 : le transport rig.mjs -> serveur -> application
/// est prouvé par tests/JarvitelPorteCheck) ; la carte qu'elle fait naître est lue par <see cref="PorteJarvitel.EnAttente"/> et tranchée par
/// <see cref="PorteJarvitel.Decider"/>, les deux appels de la carte de la barre (web/src/composants/ConfirmationJarvitel.tsx).
///   1. Refuser : la demande finit « refusé par l'agent » (rig.mjs : code 5), les comptes des commandes par état et le journal des gestes
///      sont inchangés.
///   2. Confirmer : elle finit « execute » (rig.mjs : code 0) avec la commande validée ; en base elle est « V » au nom de l'agent
///      (CMDWB_ID_UTLST = son IdV2), l'« à voir » reste à traiter ; relu par « lire commandes-web-du-jour », le stock n'a plus que l'« à voir ».
/// Les commandes du jour sont celles du jeu : 4100001 (la commande 3700001 de Sondes/CommandesWeb.cs, reçue aujourd'hui, dossier unique
/// au SIREN reçu : elle se valide) et 4100002 (aucun débiteur : « à voir »). Le contenu exact des outils est prouvé par
/// tests/CommandesWebCheck (section 12) ; ici, l'enchaînement commande -> porte -> carte -> écriture.
/// </summary>
public static class JarvitelMains
{
    public const string Code = "PROC_COMMANDES_WEB";
    public const string Fichiers = "Pont/PorteJarvitel.cs + Pont/OutilsJarvitelCommandesWeb.cs";
    public const string Chemin = "Barre Jarvitel › « traite les commandes web du jour » (agir, Refuser puis Confirmer)";
    public const int AValider = 4100001;
    public const int AVoir = 4100002;
    private static readonly TimeSpan Attente = TimeSpan.FromSeconds(90);

    /// <summary>Les deux commandes du jour, copiées de 3700001 (jouée avant elles par Sondes/CommandesWeb.cs) : le jeu est rejoué sans doublon.</summary>
    public const string Jeu = """
        INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE, CMDWB_FAMILLE,
            CMDWB_TYPE_PRODUIT, CMDWB_ORIGINE, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_NOM_REQUERANT, CMDWB_ETAT, CMDWB_FLUX)
        SELECT v.Id, v.Reference, v.Reference + '-1', DATEADD(hour, v.Heure, @aujourdhui), c.CMDWB_FAMILLE, c.CMDWB_TYPE_PRODUIT, c.CMDWB_ORIGINE,
               ISNULL(v.Siren, c.CMDWB_SIREN), ISNULL(v.Denomination, c.CMDWB_DENOMINATION), c.CMDWB_NOM_REQUERANT, 'A', c.CMDWB_FLUX
        FROM (VALUES (4100001, 'SONDE-JARVITEL-1', 11, NULL, NULL),
                     (4100002, 'SONDE-JARVITEL-2', 12, '000000000', 'SONDE JARVITEL SANS DEBITEUR')) AS v(Id, Reference, Heure, Siren, Denomination)
        JOIN v2.COMMANDE_WEB AS c ON c.CMDWB_ID_CMDWB = 3700001
        WHERE NOT EXISTS (SELECT 1 FROM v2.COMMANDE_WEB AS x WHERE x.CMDWB_ID_CMDWB = v.Id);
        """;

    /// <summary>Joue le parcours ; <paramref name="agent"/> est le compte du client de <paramref name="c"/>, <paramref name="lecteur"/> la session
    /// que le banc rend ensuite à l'application.</summary>
    public static async Task<PreuveSonde> JouerAsync(ContexteSonde c, string agent, ClientServeur lecteur)
    {
        await c.Sql(Jeu);
        var poses = await c.Valeur($"SELECT COUNT(*) FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB IN ({AValider}, {AVoir}) AND CMDWB_ETAT = 'A'");
        if (poses != "2")
            return new(false, false, $"commandes du jour non posées ({poses}/2 à traiter) : la commande 3700001 de Sondes/CommandesWeb.cs manque à la base");
        var serveurAvant = OutilsJarvitelCommandesWeb.Serveur;
        OutilsJarvitelCommandesWeb.Serveur = () => c.Client;
        // L'application de l'agent : sa session sur le greffe, comme au lancement ; la carte dit son nom, l'écriture est à son nom.
        await SessionAgent.PreparerAsync(() => c.Client, [$"greffe={c.Greffe}"], c.Greffe);
        var porte = PorteJarvitel.Ouvrir(new OptionsPorteJarvitel());
        try
        {
            return await SurLaPorteAsync(c, agent, porte);
        }
        finally
        {
            await porte.DisposeAsync();
            OutilsJarvitelCommandesWeb.Serveur = serveurAvant;
            await SessionAgent.PreparerAsync(() => lecteur, [$"greffe={c.Greffe}"], c.Greffe);
        }
    }

    private static async Task<PreuveSonde> SurLaPorteAsync(ContexteSonde c, string agent, PorteJarvitel porte)
    {
        var parametres = $$"""{"commandes":[{{AValider}},{{AVoir}}]}""";
        Task<string> Comptes() => c.Valeur("""
            SELECT STRING_AGG(CONCAT(CMDWB_ETAT, ':', n), ',') WITHIN GROUP (ORDER BY CMDWB_ETAT)
            FROM (SELECT CMDWB_ETAT, COUNT(*) AS n FROM v2.COMMANDE_WEB GROUP BY CMDWB_ETAT) AS x
            """);

        // 1. REFUSER : rien n'est écrit.
        var (comptesAvant, journalAvant) = (await Comptes(), await c.Journal());
        var refus = await AgirAsync(porte, parametres, accepte: false);
        if (refus.Echec is { } e1) return new(false, false, $"refus : {e1}");
        var (comptesRefus, journalRefus) = (await Comptes(), await c.Journal());
        if (refus.Code != 5 || !refus.Sortie.Contains("refusé par l'agent", StringComparison.Ordinal))
            return new(false, false, $"refus : la demande a rendu {refus.Code} (attendu 5, « refusé par l'agent ») : {Court(refus.Sortie)}");
        if (comptesRefus != comptesAvant || journalRefus != journalAvant)
            return new(false, false, $"refus : la base a changé (commandes {comptesAvant} -> {comptesRefus}, journal {journalAvant} -> {journalRefus})");

        // 2. CONFIRMER : la commande qui se valide passe « V » au nom de l'agent ; l'« à voir » reste.
        var accord = await AgirAsync(porte, parametres, accepte: true);
        if (accord.Echec is { } e2) return new(false, false, $"accord : {e2}");
        using var sortie = JsonDocument.Parse(accord.Sortie);
        var validees = sortie.RootElement.TryGetProperty("resultat", out var r) && r.TryGetProperty("validees", out var v)
            ? v.EnumerateArray().Select(x => x.GetProperty("commande").GetInt32()).ToArray() : [];
        if (accord.Code != 0 || validees is not [AValider])
            return new(true, false, $"accord : la demande a rendu {accord.Code}, validées [{string.Join(",", validees)}] (attendu 0, [{AValider}]) : {Court(accord.Sortie)}");
        var idV2 = await c.Valeur($"SELECT ISNULL(CAST(IdV2 AS varchar(10)), '') FROM soc.Compte WHERE CompteWindows = '{agent.Replace("'", "''")}'");
        var etats = await c.Valeur($"""
            SELECT STRING_AGG(CONCAT(CMDWB_ID_CMDWB, '=', CMDWB_ETAT, '/', ISNULL(CAST(CMDWB_ID_UTLST AS varchar(10)), '-')), ',')
                   WITHIN GROUP (ORDER BY CMDWB_ID_CMDWB)
            FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB IN ({AValider}, {AVoir})
            """);
        if (idV2.Length == 0 || etats != $"{AValider}=V/{idV2},{AVoir}=A/-")
            return new(true, false, $"accord : en base « {etats} » (attendu {AValider}=V/{idV2} au nom de {agent}, {AVoir}=A/-)");

        // 3. RELU par la porte : le stock à traiter n'a plus que l'« à voir ».
        var lu = await porte.TraiterAsync(CommandesMainsJarvitel.Lire, "commandes-web-du-jour", "{}", null);
        using var stock = JsonDocument.Parse(lu.Corps);
        var ids = stock.RootElement.TryGetProperty("resultat", out var s) && s.TryGetProperty("commandes", out var l)
            ? l.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).ToHashSet() : [];
        if (lu.Code != 200 || ids.Contains(AValider) || !ids.Contains(AVoir))
            return new(true, false, $"relecture : lire commandes-web-du-jour a rendu {lu.Code}, {AValider} {(ids.Contains(AValider) ? "encore" : "plus")} "
                                    + $"dans le stock, {AVoir} {(ids.Contains(AVoir) ? "toujours" : "absente")}");
        return new(true, true, $"carte « {accord.Resume} » : refusée, code 5, rien d'écrit (commandes {comptesAvant}, journal {journalAvant}) ; "
                               + $"confirmée, code 0, {AValider} validée au nom de {agent} (IdV2 {idV2}), {AVoir} reste à voir ; stock relu par la porte");
    }

    private sealed record Passage(int Code, string Sortie, string Resume, string? Echec);

    /// <summary>Remet « agir commandes-web-traiter » à la porte, lit SA carte, vérifie ses lignes, la tranche comme la barre, puis attend l'état
    /// final de la demande, comme rig.mjs : « execute » = code 0, « refuse » = code 5, « erreur » = code 6.</summary>
    private static async Task<Passage> AgirAsync(PorteJarvitel porte, string parametres, bool accepte)
    {
        var agir = await porte.TraiterAsync(CommandesMainsJarvitel.Agir, "commandes-web-traiter", parametres, null);
        if (agir.Code != 202) return new(agir.Code, agir.Corps, "", $"pas de carte : la préparation a rendu {agir.Code} ({Court(agir.Corps)})");
        if (PorteJarvitel.EnAttente().SingleOrDefault(d => d.Outil == "commandes-web-traiter") is not { } carte)
            return new(agir.Code, agir.Corps, "", "la demande préparée n'attend pas l'agent");
        string? defaut = carte.Lignes is [var valide, var aVoir]
                         && valide.StartsWith("Je valide SONDE-JARVITEL-1 ", StringComparison.Ordinal)
                         && aVoir.StartsWith("À voir SONDE-JARVITEL-2 ", StringComparison.Ordinal)
            ? null : $"carte inattendue : {string.Join(" | ", carte.Lignes)}";
        // Une carte fausse est refusée : rien ne s'écrit sur une préparation qu'on n'a pas reconnue.
        var tranchee = PorteJarvitel.Decider(carte.Id, defaut is null && accepte);
        if (!tranchee) defaut ??= "la porte n'attendait plus la décision";
        var limite = DateTime.Now + Attente;
        ReponsePorteJarvitel etat;
        string statut;
        do
        {
            etat = await porte.TraiterAsync(CommandesMainsJarvitel.Demande, carte.Id, null, null);
            using var lu = JsonDocument.Parse(etat.Corps);
            statut = lu.RootElement.TryGetProperty("statut", out var s) ? s.GetString() ?? "" : "";
            if (statut is "en-attente" or "en-cours") await Task.Delay(100);
        }
        while (statut is "en-attente" or "en-cours" && DateTime.Now < limite);
        if (statut is "en-attente" or "en-cours") defaut ??= $"la demande n'a pas fini en {Attente.TotalSeconds:0} s après la décision";
        if (PorteJarvitel.EnAttente().Length != 0) defaut ??= "une demande attend encore après la décision";
        var code = statut switch { "execute" => 0, "refuse" => 5, "erreur" => 6, _ => -1 };
        return new(code, etat.Corps, carte.Resume, defaut);
    }

    private static string Court(string texte) => texte.Length > 300 ? texte[..300] + "…" : texte.ReplaceLineEndings(" ");
}

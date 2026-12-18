using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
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
/// jour » tel qu'Autowin le joue, moins Autowin. La porte de l'application (Pont/PorteJarvitel.cs) s'ouvre dans ce banc, sur le serveur en
/// mémoire et au nom de l'agent du banc ; le VRAI client, <c>node Outils/Jarvitel/rig.mjs agir commandes-web-traiter</c>, prépare et
/// attend ; la carte qu'il fait naître est lue par <see cref="PorteJarvitel.EnAttente"/> et tranchée par <see cref="PorteJarvitel.Decider"/>,
/// les deux appels de la carte de la barre (web/src/composants/ConfirmationJarvitel.tsx).
///   1. Refuser : rig.mjs sort en code 5 « refusé par l'agent », les comptes des commandes par état et le journal des gestes sont inchangés.
///   2. Confirmer : rig.mjs sort en code 0 avec la commande validée ; en base elle est « V » au nom de l'agent (CMDWB_ID_UTLST = son IdV2),
///      l'« à voir » reste à traiter ; relu par <c>rig.mjs lire commandes-web-du-jour</c>, le stock n'a plus que l'« à voir ».
/// Les commandes du jour sont celles du jeu : 4100001 (la commande 3700001 de Sondes/CommandesWeb.cs, reçue aujourd'hui, dossier unique
/// au SIREN reçu : elle se valide) et 4100002 (aucun débiteur : « à voir »). Le contenu exact des outils est prouvé par
/// tests/CommandesWebCheck (section 12) ; ici, l'enchaînement client -> porte -> carte -> écriture.
/// </summary>
public static class JarvitelMains
{
    public const string Code = "PROC_COMMANDES_WEB";
    public const string Fichiers = "Pont/PorteJarvitel.cs + Pont/OutilsJarvitelCommandesWeb.cs + Outils/Jarvitel/rig.mjs";
    public const string Chemin = "Barre Jarvitel › « traite les commandes web du jour » (rig.mjs agir, Refuser puis Confirmer)";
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
    /// que le banc rend ensuite à l'application, <paramref name="racine"/> le dépôt (pour rig.mjs).</summary>
    public static async Task<PreuveSonde> JouerAsync(ContexteSonde c, string agent, ClientServeur lecteur, string racine)
    {
        await c.Sql(Jeu);
        var poses = await c.Valeur($"SELECT COUNT(*) FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB IN ({AValider}, {AVoir}) AND CMDWB_ETAT = 'A'");
        if (poses != "2")
            return new(false, false, $"commandes du jour non posées ({poses}/2 à traiter) : la commande 3700001 de Sondes/CommandesWeb.cs manque à la base");
        var rig = Path.Combine(racine, "Outils", "Jarvitel", "rig.mjs");
        var portes = Path.Combine(Path.GetTempPath(), "parcours-jarvitel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(portes);
        var serveurAvant = OutilsJarvitelCommandesWeb.Serveur;
        OutilsJarvitelCommandesWeb.Serveur = () => c.Client;
        // L'application de l'agent : sa session sur le greffe, comme au lancement ; la carte dit son nom, l'écriture est à son nom.
        await SessionAgent.PreparerAsync(() => c.Client, [$"greffe={c.Greffe}"], c.Greffe);
        var porte = PorteJarvitel.Ouvrir(new OptionsPorteJarvitel { Dossier = portes, Greffe = c.Greffe, Agent = agent });
        try
        {
            return await SurLaPorteAsync(c, agent, rig, portes);
        }
        finally
        {
            await porte.DisposeAsync();
            OutilsJarvitelCommandesWeb.Serveur = serveurAvant;
            await SessionAgent.PreparerAsync(() => lecteur, [$"greffe={c.Greffe}"], c.Greffe);
            try { Directory.Delete(portes, recursive: true); } catch (IOException) { /* fichier encore ouvert : le dossier temporaire le garde */ }
        }
    }

    private static async Task<PreuveSonde> SurLaPorteAsync(ContexteSonde c, string agent, string rig, string portes)
    {
        var parametres = $$"""{"commandes":[{{AValider}},{{AVoir}}]}""";
        Task<string> Comptes() => c.Valeur("""
            SELECT STRING_AGG(CONCAT(CMDWB_ETAT, ':', n), ',') WITHIN GROUP (ORDER BY CMDWB_ETAT)
            FROM (SELECT CMDWB_ETAT, COUNT(*) AS n FROM v2.COMMANDE_WEB GROUP BY CMDWB_ETAT) AS x
            """);

        // 1. REFUSER : rien n'est écrit.
        var (comptesAvant, journalAvant) = (await Comptes(), await c.Journal());
        var refus = await AgirAsync(rig, portes, parametres, accepte: false);
        if (refus.Echec is { } e1) return new(false, false, $"refus : {e1}");
        var (comptesRefus, journalRefus) = (await Comptes(), await c.Journal());
        if (refus.Code != 5 || !refus.Sortie.Contains("refusé par l'agent", StringComparison.Ordinal))
            return new(false, false, $"refus : rig.mjs a rendu {refus.Code} (attendu 5, « refusé par l'agent ») : {Court(refus.Sortie)}");
        if (comptesRefus != comptesAvant || journalRefus != journalAvant)
            return new(false, false, $"refus : la base a changé (commandes {comptesAvant} -> {comptesRefus}, journal {journalAvant} -> {journalRefus})");

        // 2. CONFIRMER : la commande qui se valide passe « V » au nom de l'agent ; l'« à voir » reste.
        var accord = await AgirAsync(rig, portes, parametres, accepte: true);
        if (accord.Echec is { } e2) return new(false, false, $"accord : {e2}");
        using var sortie = JsonDocument.Parse(accord.Sortie);
        var validees = sortie.RootElement.TryGetProperty("resultat", out var r) && r.TryGetProperty("validees", out var v)
            ? v.EnumerateArray().Select(x => x.GetProperty("commande").GetInt32()).ToArray() : [];
        if (accord.Code != 0 || validees is not [AValider])
            return new(true, false, $"accord : rig.mjs a rendu {accord.Code}, validées [{string.Join(",", validees)}] (attendu 0, [{AValider}]) : {Court(accord.Sortie)}");
        var idV2 = await c.Valeur($"SELECT ISNULL(CAST(IdV2 AS varchar(10)), '') FROM soc.Compte WHERE CompteWindows = '{agent.Replace("'", "''")}'");
        var etats = await c.Valeur($"""
            SELECT STRING_AGG(CONCAT(CMDWB_ID_CMDWB, '=', CMDWB_ETAT, '/', ISNULL(CAST(CMDWB_ID_UTLST AS varchar(10)), '-')), ',')
                   WITHIN GROUP (ORDER BY CMDWB_ID_CMDWB)
            FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB IN ({AValider}, {AVoir})
            """);
        if (idV2.Length == 0 || etats != $"{AValider}=V/{idV2},{AVoir}=A/-")
            return new(true, false, $"accord : en base « {etats} » (attendu {AValider}=V/{idV2} au nom de {agent}, {AVoir}=A/-)");

        // 3. RELU par le client : le stock à traiter n'a plus que l'« à voir ».
        var lu = await RigAsync(rig, portes, "lire", "commandes-web-du-jour");
        using var stock = JsonDocument.Parse(lu.Sortie);
        var ids = stock.RootElement.TryGetProperty("resultat", out var s) && s.TryGetProperty("commandes", out var l)
            ? l.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).ToHashSet() : [];
        if (lu.Code != 0 || ids.Contains(AValider) || !ids.Contains(AVoir))
            return new(true, false, $"relecture : rig.mjs lire commandes-web-du-jour a rendu {lu.Code}, {AValider} {(ids.Contains(AValider) ? "encore" : "plus")} "
                                    + $"dans le stock, {AVoir} {(ids.Contains(AVoir) ? "toujours" : "absente")}");
        return new(true, true, $"carte « {accord.Resume} » : refusée, rig.mjs code 5, rien d'écrit (commandes {comptesAvant}, journal {journalAvant}) ; "
                               + $"confirmée, code 0, {AValider} validée au nom de {agent} (IdV2 {idV2}), {AVoir} reste à voir ; stock relu par rig.mjs");
    }

    private sealed record Passage(int Code, string Sortie, string Resume, string? Echec);

    /// <summary>Lance <c>rig.mjs agir</c>, attend SA carte à la porte, vérifie ses lignes, la tranche comme la barre, puis attend la fin du client.</summary>
    private static async Task<Passage> AgirAsync(string rig, string portes, string parametres, bool accepte)
    {
        using var node = Lancer(rig, portes, "agir", "commandes-web-traiter", parametres);
        var sortie = node.StandardOutput.ReadToEndAsync();
        var journal = node.StandardError.ReadToEndAsync();
        DemandeJarvitelVue? carte = null;
        var limite = DateTime.Now + Attente;
        while (carte is null && !node.HasExited && DateTime.Now < limite)
        {
            carte = PorteJarvitel.EnAttente().SingleOrDefault(d => d.Outil == "commandes-web-traiter");
            if (carte is null) await Task.Delay(100);
        }
        if (carte is null)
        {
            if (!node.HasExited) node.Kill(entireProcessTree: true);
            await node.WaitForExitAsync();
            return new(node.ExitCode, await sortie, "", $"aucune carte à la porte en {Attente.TotalSeconds:0} s (rig.mjs {node.ExitCode} : {Court(await sortie + await journal)})");
        }
        string? defaut = carte.Lignes is [var valide, var aVoir]
                         && valide.StartsWith("Je valide SONDE-JARVITEL-1 ", StringComparison.Ordinal)
                         && aVoir.StartsWith("À voir SONDE-JARVITEL-2 ", StringComparison.Ordinal)
            ? null : $"carte inattendue : {string.Join(" | ", carte.Lignes)}";
        // Une carte fausse est refusée : rien ne s'écrit sur une préparation qu'on n'a pas reconnue.
        var tranchee = PorteJarvitel.Decider(carte.Id, defaut is null && accepte);
        if (!await AttendreAsync(node)) defaut ??= $"rig.mjs ne s'est pas arrêté en {Attente.TotalSeconds:0} s après la décision";
        if (!tranchee) defaut ??= "la porte n'attendait plus la décision";
        if (PorteJarvitel.EnAttente().Length != 0) defaut ??= "une demande attend encore après la décision";
        return new(node.ExitCode, await sortie, carte.Resume, defaut);
    }

    private static async Task<(int Code, string Sortie)> RigAsync(string rig, string portes, params string[] arguments)
    {
        using var node = Lancer(rig, portes, arguments);
        var sortie = node.StandardOutput.ReadToEndAsync();
        _ = node.StandardError.ReadToEndAsync();
        if (!await AttendreAsync(node)) return (-1, await sortie);
        return (node.ExitCode, await sortie);
    }

    /// <summary>Le vrai client d'Autowin, visant CETTE application (--app) dans le dossier de portes du banc (RIGV3_PORTES).</summary>
    private static Process Lancer(string rig, string portes, params string[] arguments)
    {
        var info = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        info.ArgumentList.Add(rig);
        info.ArgumentList.Add("--app");
        info.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        foreach (var a in arguments) info.ArgumentList.Add(a);
        info.Environment[PorteJarvitel.VariableDossier] = portes;
        return Process.Start(info) ?? throw new InvalidOperationException("node n'a pas démarré : il faut Node.js pour jouer rig.mjs.");
    }

    private static async Task<bool> AttendreAsync(Process node)
    {
        using var delai = new CancellationTokenSource(Attente);
        try { await node.WaitForExitAsync(delai.Token); return true; }
        catch (OperationCanceledException) { node.Kill(entireProcessTree: true); return false; }
    }

    private static string Court(string texte) => texte.Length > 300 ? texte[..300] + "…" : texte.ReplaceLineEndings(" ");
}

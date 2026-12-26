using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES COURRIELS D'ALERTE DES COMMANDES D'INFOGREFFE (lot 30 du plan-9ec7f16d, 25/12/2026). RIG v2 : EdiTraitementCommandeBilanActe.cs (Edi\DLL\EdiMetier\EdiCmdWeb\Integrer_Rig), AlerteCommandeMiseEnPlace et
/// AlerteCommandeAnnuler. Une piece commandee qui n'a pas son image attend : le greffe et Amitel sont prevenus, relances tous les sept jours, puis avertis quand la commande est servie.
/// MESURE, greffe 3801, RIG_DEV : 13 alertes encore ouvertes datees de 2025 ou 2026 (ACTDP_CMDWEB_DATE_ALERTE) ; RIG v2 efface la date quand la piece est servie, et ne garde pas ces courriels : le nombre
/// envoye n'est pas connu. ICI ils sont traces par le service commun.
/// ETEINT tant que « Echanges:Infogreffe:CourrielExpediteur » est vide. Destinataire : « Echanges:Infogreffe:&lt;greffe&gt;:CourrielAlerte » (MiseAlerteEmail&lt;greffe&gt; de la base EDI), copie a
/// « Echanges:Infogreffe:CourrielAlerteAmitel » (MiseAlerteEmailDefaut), ou lui seul. ECART NOMME : « Nous avons traité la commande » (RIG v2 ecrivait « traiter »).
/// </summary>
public static class AlertesCommandesWeb
{
    public const string CleExpediteur = "Echanges:Infogreffe:CourrielExpediteur", CleAmitel = "Echanges:Infogreffe:CourrielAlerteAmitel";
    public const int JoursAvantRelance = 7;

    /// <summary>Un courriel d'alerte, et ce qu'il faut noter sur la piece une fois confie au service.</summary>
    public sealed record Alerte(int Piece, bool Servie, string Sujet, string Html, string Texte);

    private const string Pieces = """
        SELECT a.Id, a.IdFluxCommandeWeb AS Flux, a.AlerteCommandeWebLe AS Alerte, ISNULL(a.Description, '') AS Description, ISNULL(d.NumeroDepot, '') AS Depot, CONVERT(datetime, d.DateDepot) AS DeposeLe,
            s.Id AS Dossier, s.NumeroGestion AS Gestion, ISNULL(s.Siren, '') AS Siren, LTRIM(CONCAT(CASE WHEN i.Denomination IS NULL THEN CONCAT(c.LibelleAbrege, ' ') END, ISNULL(i.Denomination, CONCAT(i.Patronyme, ' ', i.Prenom)))) AS Nom,
            LTRIM(RTRIM(CONCAT(x.NumeroVoie, ' ', x.ComplementNumero, ' ', ISNULL(v.Libelle, x.TypeVoie), ' ', x.NomVoie))) AS Voie, CONCAT(x.CodePostal, ' ', x.Localite) AS Ville
        FROM rcs.ActeDepose AS a LEFT JOIN rcs.Depot AS d ON d.Id = a.IdDepot
            OUTER APPLY (SELECT TOP (1) t.IdDossier FROM rcs.Action AS t WHERE t.IdDepot = a.IdDepot AND t.IdDossier IS NOT NULL ORDER BY t.Id) AS t
            LEFT JOIN rcs.Dossier AS s ON s.Id = t.IdDossier LEFT JOIN rcs.Identite AS i ON i.Id = s.IdIdentite LEFT JOIN ref.Civilite AS c ON c.Code = i.Civilite
            LEFT JOIN rcs.Adresse AS x ON x.Id = i.IdAdresse LEFT JOIN ref.TypeVoie AS v ON v.Code = x.TypeVoie
        WHERE (a.IdFluxCommandeWeb IS NOT NULL AND a.GuidDocument IS NULL AND (a.AlerteCommandeWebLe IS NULL OR a.AlerteCommandeWebLe < @relance)) OR (a.IdFluxCommandeWeb IS NULL AND a.AlerteCommandeWebLe IS NOT NULL)
        ORDER BY a.Id
        """;

    public static async Task<bool> DuesAsync(SqlConnection baseGreffe, DateTime le, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"SELECT CASE WHEN EXISTS (SELECT 1 FROM rcs.ActeDepose AS a WHERE {Pieces[(Pieces.IndexOf("WHERE (a.Id", StringComparison.Ordinal) + 6)..Pieces.LastIndexOf("ORDER BY", StringComparison.Ordinal)]}) THEN 1 ELSE 0 END", baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@relance", SqlDbType.DateTime2) { Value = le.AddDays(-JoursAvantRelance) });
        return (int)(await cmd.ExecuteScalarAsync(ct))! == 1;
    }

    /// <summary>Les alertes a envoyer. Une piece que l'agent a retiree de sa commande (« pièces non numérisées en attente ») n'a pas ete servie : son alerte s'eteint sans courriel, comme dans RIG v2.</summary>
    public static async Task<IReadOnlyList<Alerte>> ComposerAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, string nomGreffe, DateTime le, CancellationToken ct)
    {
        var alertes = new List<Alerte>();
        foreach (var p in await LigneKbis.LireAsync(baseGreffe, null, Pieces, ct, ("@relance", le.AddDays(-JoursAvantRelance))))
        {
            var id = p.N("Id")!.Value;
            var (acte, dossier) = ($"'{p.T("Description")}' {p.T("Depot")}", p.T("Gestion") + (p.T("Siren").Length > 0 ? $" (Siren : {Regex.Replace(p.T("Siren"), "(...)(...)(...)", "$1 $2 $3")})" : ""));
            if (p.N("Flux") is not { } flux)
            {
                var demande = (await LigneKbis.LireAsync(baseGreffe, null, """
                    SELECT TOP (1) m.DMND_NUM_DEMANDE AS Numero FROM v2.LIGNE_EDITION AS l JOIN v2.DEMANDE AS m ON m.DMND_ID_DMND = l.LGEDT_ID_DMND
                    WHERE m.DMND_ID_DSRCS = @s AND m.DMND_CODE_PROSS = 'CMD_WEB' AND CONCAT(l.LGEDT_TEXTE_PARAMETRE, ';') LIKE @p ORDER BY l.LGEDT_ID_LGEDT DESC
                    """, ct, ("@s", p.N("Dossier") ?? 0), ("@p", $"%idActeDepose={id.ToString(CultureInfo.InvariantCulture)};%"))).FirstOrDefault()?.T("Numero").Trim();
                if (demande is null) { await NoterAsync(baseGreffe, id, null, ct); continue; }
                alertes.Add(Courriel(id, true, $"Traitement de {acte} du dossier {dossier} pour le greffe {greffe}/{nomGreffe}",
                    $"Nous avons traité la commande Web de l'acte {acte} du dossier {dossier}\nLe numéro de la demande RIG est '{demande}'\n\nCordialement\n"));
                continue;
            }
            var texte = new StringBuilder($"Nous avons reçu une commande Web de l'acte {acte} du dossier {dossier}\n{p.T("Nom")} {p.T("Voie")} {p.T("Ville")}".TrimEnd());
            texte.Append(CultureInfo.InvariantCulture, $"\n\nCet acte, déposé le {p.D("DeposeLe"):dd\\/MM\\/yyyy}, n'est pas numérisé.\n\nNous attendons la numérisation afin d'honorer la commande pour le client :\n{await ClientAsync(commune, flux, ct)}\n\nCordialement\n");
            alertes.Add(Courriel(id, false, $"Commande Web de {acte} du dossier {dossier} pour le greffe {greffe}/{nomGreffe}", texte.ToString()));
        }
        return alertes;
    }

    private static Alerte Courriel(int piece, bool servie, string sujet, string texte)
        => new(piece, servie, sujet, WebUtility.HtmlEncode(texte).Replace("\n", "<br />", StringComparison.Ordinal), texte.Replace("\n", "\r\n", StringComparison.Ordinal));

    /// <summary>Le nom et l'adresse du client, dans le flux de sa commande.</summary>
    private static async Task<string> ClientAsync(SqlConnection commune, int flux, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT Flux FROM edi.FluxEntrant WHERE Id = @id", commune);
        cmd.Parameters.AddWithValue("@id", flux);
        if (await cmd.ExecuteScalarAsync(ct) is not byte[] octets) return "(commande reçue avant la V3)";
        var l = MessagesExtelia.Lire(octets).SelectSingleNode("//*[local-name()='coordonneesLivraison']");
        string V(string n) => MessagesExtelia.Valeur(l, $"*[local-name()='{n}']").Trim();
        return string.Join('\n', new[] { V("adresseLigne1"), V("adresseLigne2"), V("adresseLigne3"), V("adresseLigne4"), $"{V("codePostal")} {V("bureauDistributeur")}".Trim() }.Where(x => x.Length > 0));
    }

    /// <summary>La date de l'alerte ; null : elle est close.</summary>
    public static async Task NoterAsync(SqlConnection baseGreffe, int piece, DateTime? le, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("UPDATE rcs.ActeDepose SET AlerteCommandeWebLe = @le WHERE Id = @id", baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = (object?)le ?? DBNull.Value });
        cmd.Parameters.AddWithValue("@id", piece);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Envoie les alertes dues ; rend ce qui n'a pas pu partir (la piece reste due, elle repart au passage suivant).</summary>
    internal static async Task<IReadOnlyList<string>> EnvoyerAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, string nomGreffe, IConfiguration configuration, Courriels.ServiceCourriels? service, DateTime le, CancellationToken ct)
    {
        var (expediteur, amitel, propre) = (configuration[CleExpediteur]?.Trim() ?? "", configuration[CleAmitel]?.Trim() ?? "", configuration[$"Echanges:Infogreffe:{greffe}:CourrielAlerte"]?.Trim() ?? "");
        var destinataires = string.Join(";", new[] { propre, amitel }.Where(a => a.Length > 0 && a != "-").Distinct(StringComparer.OrdinalIgnoreCase));
        if (service is null || expediteur.Length == 0 || destinataires.Length == 0) return [];
        var rates = new List<string>();
        foreach (var a in await ComposerAsync(baseGreffe, commune, greffe, nomGreffe, le, ct))
        {
            try
            {
                var envoi = await service.EnvoyerComposeAsync(greffe, new Courriels.CourrielCompose("ALERTE_COMMANDE_WEB", expediteur, destinataires, a.Sujet, a.Texte, a.Html, Origine: "EDI", Agent: MessagesExtelia.AgentEdi), ct);
                if (envoi.Erreur is { } erreur) rates.Add($"Alerte « {a.Sujet} » non envoyée : {erreur}");
                else await NoterAsync(baseGreffe, a.Piece, a.Servie ? null : le, ct);
            }
            catch (Exception e) when (e is SqlException or IOException or InvalidOperationException) { rates.Add($"Alerte « {a.Sujet} » non envoyée : {e.Message}"); }
        }
        return rates;
    }
}

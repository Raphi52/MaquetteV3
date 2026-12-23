using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES MENTIONS ET RADIATIONS D'OFFICE DU TRIBUNAL, PASSÉES SEULES (EDI « MOF_ROF_PC », lot 14 du plan-9ec7f16d, 23/12/2026).
/// La V2 (Edi\DLL\EdiMetier\EdiMofRofPc\EdiMofRofPcEdiSortant.cs) prend chaque jour, à partir de 16 h (EDI_SORTANT_GREFFE.EDSOGR_IDENTIFIANT : une autre heure par
/// greffe), les lignes EDI_MOF échues et en fait un fichier XML par formalité, qu'un robot saisit. La V3 n'a ni fichier ni robot : elle joue, ligne par ligne, le
/// geste de l'écran « Mentions d'office du tribunal » (EcrivainMentionsOfficeTribunal.cs), avec ses contrôles, sa transaction et sa trace au journal des gestes.
/// Une ligne refusée reste à l'écran et va au journal technique, une fois par jour ; elle n'arrête pas les autres.
/// ÉTEINT tant que <see cref="CleGreffes"/> est vide : tant que RIG v2 passe encore les siennes, les deux les inscriraient.
/// </summary>
public sealed class MentionsOfficeAutomatiques(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision,
                                               IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string CleGreffes = "Echanges:MentionsOffice:Greffes", NomTraitement = "echanges-mof-rof", Charge = "inscrire";

    /// <summary>L'heure de départ (« 16:00 », _HEURE_PAR_DEFAULT) ; « Echanges:MentionsOffice:Heure:3801 » pour un greffe.</summary>
    public const string CleHeure = "Echanges:MentionsOffice:Heure";

    /// <summary>Son compte dans la base du greffe (soc.Compte, créé désactivé : le journal des gestes n'écrit qu'au nom d'un compte).</summary>
    public const string CompteWindows = "rigv3.mentions-office";

    private const string Agent = "Mentions d'office automatiques";

    private readonly ConcurrentDictionary<(string Greffe, DateOnly Jour), ConcurrentDictionary<int, bool>> essayees = new();

    public override string Nom => NomTraitement;

    private bool DejaEssayee(string greffe, int id) => essayees.TryGetValue((greffe, DateOnly.FromDateTime(Maintenant())), out var e) && e.ContainsKey(id);

    private async Task<List<int>> DuesAsync(SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var ids = new List<int>();
        await using var cmd = new SqlCommand($"SELECT m.EDIMOF_ID_EDIMOF FROM v2.EDI_MOF AS m WHERE {EcrivainMentionsOfficeTribunal.AInscrire} ORDER BY m.EDIMOF_NUM_GESTION, m.EDIMOF_DATE_EFFET, m.EDIMOF_ID_EDIMOF;", baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime) { Value = Maintenant() });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) if (!DejaEssayee(greffe, r.GetInt32(0))) ids.Add(r.GetInt32(0));
        return ids;
    }

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        if (local.TimeOfDay < Heure($"{CleHeure}:{greffe.Code}", Heure(CleHeure, new TimeSpan(16, 0, 0)))) return [];
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        return (await DuesAsync(baseGreffe, greffe.Code, ct)).Count > 0 ? [Charge] : [];
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge != Charge) throw ChargeInconnue(charge);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        var erreurs = new List<string>();
        var ids = await DuesAsync(baseGreffe, greffe, ct);
        if (ids.Count == 0) return erreurs;
        var agent = await AgentAsync(baseGreffe, ct);
        foreach (var ancien in essayees.Keys.Where(k => k.Jour != DateOnly.FromDateTime(Maintenant())).ToList()) essayees.TryRemove(ancien, out _);
        var dujour = essayees.GetOrAdd((greffe, DateOnly.FromDateTime(Maintenant())), _ => new());
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            dujour[id] = true;
            string? refus;
            try
            {
                var r = await EcrivainsEcrans.JouerAsync(new EcrivainMentionsOfficeTribunal(), baseGreffe,
                    new GesteEcran(TypeGeste.Agir, [id.ToString(CultureInfo.InvariantCulture)], new Dictionary<string, string>()) { Nom = EcrivainMentionsOfficeTribunal.Inscrire },
                    agent, Maintenant(), numeros, ct);
                refus = r.Fait ? null : string.Join(" ", new[] { r.Message }.Concat((r.Erreurs ?? []).Select(e => e.Message)).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct());
            }
            catch (Exception e) when (e is SqlException or InvalidOperationException) { refus = e.Message; }
            if (refus is not null) erreurs.Add($"Mention d'office {id} du greffe {greffe} non inscrite, elle reste à l'écran « Mentions d'office du tribunal » : {refus}");
        }
        return erreurs;
    }

    private static async Task<Appelant> AgentAsync(SqlConnection cn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            IF NOT EXISTS (SELECT 1 FROM soc.Compte WHERE CompteWindows = @compte)
                INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
                VALUES (NULL, @compte, 'automatiques', 'Mentions d''office', 'MOF', '', NULL, NULL, 1);
            SELECT Id FROM soc.Compte WHERE CompteWindows = @compte;
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@compte", SqlDbType.NVarChar, 35) { Value = CompteWindows });
        return new Appelant(Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture), CompteWindows, Agent, false, false, false);
    }
}

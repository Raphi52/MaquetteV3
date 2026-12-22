using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.Accueil;

/// <summary>Une jauge du tableau de bord : ses requêtes de RIG v2, aux noms de la base V3.</summary>
/// <param name="Depuis">« FROM … WHERE … » des demandes validées depuis @jour ; « l » est la ligne du rapport général.</param>
/// <param name="Sortie">Les réclamations et refus du jour (« FROM … WHERE » sans l'état de sortie), pour les formalités et les DCA.</param>
internal sealed record JaugeV2(string Code, string Libelle, string Depuis, string CleAgent, int DefautAgent, string CleGreffe, int DefautGreffe,
                               int Tranches, string? Sortie = null);

/// <summary>
/// TRA-003 : LES CHIFFRES CLÉS DU GREFFE, LUS DEPUIS L'ACCUEIL (lot 3 du plan-78e3a1ea, 18/12/2026). LECTURE SEULE.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_ACCUEIL) : le tableau de bord de l'accueil
/// (GraphiqueTableauDeBord.cs). Une jauge par famille (eGraphique, :20-27) compte les demandes VALIDÉES aujourd'hui : une ligne du rapport
/// général sortie en « v » depuis minuit (LRPGN_ETAT_DEMANDE_SORTIE = 'v' AND LRPGN_HEURE_FIN >= CONVERT(date, GETDATE()),
/// _ConstruireRequeteSQL :393-497) ; « SELECT COUNT(*) » sur la jointure, comme RIG v2 (une demande sortie deux fois compte deux fois).
///   - pour l'agent (UTLST_ID_UTLST = l'utilisateur, eCompteurView.OnlyUser, par défaut) ou pour tout le greffe (AllUsers) : RIG v2
///     donne AllUsers d'office au service CDG (RigConsoleAccueilConnexion.cs:63-79) ; on sert ici les deux comptes ;
///   - le haut de chaque jauge est un réglage du greffe (MAXVALUE_ONLYUSER_GRAPH_* pour l'agent, MAXVALUE_GRAPH_* pour le greffe), sinon les
///     défauts de RIG v2 (_GetParamMaxValueOnlyUser :176-198, _GetParamMaxValueAllUsers :199-221) ; ses couleurs vont du rouge au vert en 5
///     tranches (formalités, inscriptions, réquisitions) ou 4 (DCA, radiations) (_SetRanges :225-286) ;
///   - sous les formalités et les DCA, « Réclamations : n / Refus : n » du jour : sorties en « n » et en « o » (Update :537-556,
///     _ExecuteRequeteSqlFormalitesReclamees :333-376, _ExecuteRequeteSqlDcaReclames :377-392).
/// NOMS DE LA BASE V3 : ACTION_RCS est la fiche rec.ActionRegistre, INSCRIPTION la fiche rec.Inscription (Serveur/Recopie/FichesV3.cs), aux
/// identifiants de RIG v2 ; UTILISATEUR est soc.Compte (IdV2). PARAMETRAGE est soc.Reglage.
///
/// HORS DÉLAI (pas de RIG v2) : les demandes que le greffe doit encore traiter (états A, Q, I, W ; créées depuis
/// <see cref="ChiffresAccueil.JoursRegardes"/> jours ; hors commandes web, qui ont leur file) et, parmi elles, celles créées il y a plus de
/// <see cref="ChiffresAccueil.DelaiLegalJours"/> jours : la règle du widget « Délais à tenir » (Pont/WidgetsAccueil.cs, DelaisAsync), pour
/// que l'accueil dise partout le même nombre.
/// </summary>
public static class ChiffresDuGreffe
{
    /// <summary>Les sorties validées depuis minuit ; @agent est l'identifiant RIG v2 de l'agent (soc.Compte.IdV2).</summary>
    private const string Validees = "l.LRPGN_ETAT_DEMANDE_SORTIE = 'v' AND l.LRPGN_HEURE_FIN >= @jour";

    internal static readonly JaugeV2[] Jauges =
    [
        new(FamillesChiffres.Formalites, "Formalités validées", $"""
            FROM v2.INSCRIPTION_RCS INNER JOIN rec.ActionRegistre AS r ON r.IdInscriptionRegistre = INSRC_ID_INSRC
            INNER JOIN v2.DEMANDE AS d ON d.DMND_ID_ACTRC = r.Id AND r.CodeProcessus = d.DMND_CODE_PROSS
            INNER JOIN v2.LIGNE_RAPP_GENE AS l ON l.LRPGN_ID_DMND = d.DMND_ID_DMND
            WHERE {Validees}
            """, "MAXVALUE_ONLYUSER_GRAPH_RCS", 45, "MAXVALUE_GRAPH_RCS", 70, 5, """
            FROM v2.DEMANDE AS d INNER JOIN rec.ActionRegistre AS r ON d.DMND_ID_ACTRC = r.Id AND r.CodeProcessus = d.DMND_CODE_PROSS
            INNER JOIN v2.LIGNE_RAPP_GENE AS l ON l.LRPGN_ID_DMND = d.DMND_ID_DMND
            WHERE l.LRPGN_HEURE_FIN >= @jour AND r.IdPassageCfe IS NOT NULL
            """),
        new(FamillesChiffres.Dca, "DCA", $"""
            FROM rec.ActionRegistre AS r INNER JOIN v2.DEMANDE AS d ON d.DMND_ID_ACTRC = r.Id AND r.CodeProcessus = d.DMND_CODE_PROSS
            INNER JOIN v2.LIGNE_RAPP_GENE AS l ON l.LRPGN_ID_DMND = d.DMND_ID_DMND
            INNER JOIN v2.DEPOT_RCS ON r.IdDepot = DPTRC_ID_DPTRC
            WHERE {Validees} AND DPTRC_CATEGORIE_DEPOT IN ('b', 'k', 'j', 'g')
            """, "MAXVALUE_ONLYUSER_GRAPH_DCA", 140, "MAXVALUE_GRAPH_DCA", 60, 4, """
            FROM v2.DEMANDE AS d INNER JOIN v2.LIGNE_RAPP_GENE AS l ON l.LRPGN_ID_DMND = d.DMND_ID_DMND
            WHERE l.LRPGN_HEURE_FIN >= @jour AND d.DMND_CODE_PROSS IN ('DCA', 'DCADEMAT')
            """),
        new(FamillesChiffres.Inscriptions, "Inscriptions / Modifications / Renouvellements", $"""
            FROM rec.Inscription AS i INNER JOIN v2.DEMANDE AS d ON i.Id = d.DMND_ID_INSCR
            INNER JOIN v2.LIGNE_RAPP_GENE AS l ON l.LRPGN_ID_DMND = d.DMND_ID_DMND
            WHERE {Validees} AND (d.DMND_CODE_PROSS LIKE 'ins_%' OR d.DMND_CODE_PROSS IN ('CINS', 'MMA', 'REN'))
            """, "MAXVALUE_ONLYUSER_GRAPH_INSCR_PRIVILEGES", 180, "MAXVALUE_GRAPH_INSCR_PRIVILEGES", 40, 5),
        new(FamillesChiffres.Radiations, "Radiations", $"""
            FROM rec.Inscription AS i INNER JOIN v2.DEMANDE AS d ON i.Id = d.DMND_ID_INSCR
            INNER JOIN v2.LIGNE_RAPP_GENE AS l ON l.LRPGN_ID_DMND = d.DMND_ID_DMND
            WHERE {Validees} AND d.DMND_CODE_PROSS LIKE 'rad%'
            """, "MAXVALUE_ONLYUSER_GRAPH_RMI", 100, "MAXVALUE_GRAPH_RMI", 10, 4),
        new(FamillesChiffres.Requisitions, "Réquisitions", $"""
            FROM v2.DEMANDE AS d INNER JOIN v2.LIGNE_RAPP_GENE AS l ON l.LRPGN_ID_DMND = d.DMND_ID_DMND
            WHERE {Validees} AND d.DMND_CODE_PROSS IN ('requi', 'req')
            """, "MAXVALUE_ONLYUSER_GRAPH_REQUISITIONS", 100, "MAXVALUE_GRAPH_REQUISITIONS", 48, 5),
    ];

    /// <summary>Toutes les demandes validées depuis minuit, une fois chacune (le chiffre « Dossiers traités »).</summary>
    private const string Traites = """
        SELECT COUNT(DISTINCT l.LRPGN_ID_DMND), COUNT(DISTINCT CASE WHEN l.LRPGN_ID_UTLST = @agent THEN l.LRPGN_ID_DMND END)
        FROM v2.LIGNE_RAPP_GENE AS l WHERE l.LRPGN_ETAT_DEMANDE_SORTIE = 'v' AND l.LRPGN_HEURE_FIN >= @jour
        """;

    /// <summary>Les demandes à traiter et celles hors délai (la règle du widget « Délais à tenir »).</summary>
    private const string ATraiter = """
        SELECT COUNT(*), SUM(CASE WHEN d.DMND_DATE_CREATION < @limite THEN 1 ELSE 0 END)
        FROM v2.DEMANDE AS d
        WHERE d.DMND_ETAT_DEMANDE IN ('A', 'Q', 'I', 'W') AND d.DMND_DATE_CREATION >= @fenetre AND d.DMND_DATE_CREATION < @lendemain
          AND ISNULL(d.DMND_CODE_PROSS, '') <> 'CMD_WEB';
        SELECT TOP (@plafond) d.DMND_NUM_DEMANDE, ISNULL(d.DMND_NOM, ''), ISNULL(s.NumeroGestion, ''), d.DMND_DATE_CREATION
        FROM v2.DEMANDE AS d LEFT JOIN rec.DossierRcs AS s ON s.Id = d.DMND_ID_DSRCS
        WHERE d.DMND_ETAT_DEMANDE IN ('A', 'Q', 'I', 'W') AND d.DMND_DATE_CREATION >= @fenetre AND d.DMND_DATE_CREATION < @limite
          AND ISNULL(d.DMND_CODE_PROSS, '') <> 'CMD_WEB'
        ORDER BY d.DMND_DATE_CREATION, d.DMND_ID_DMND;
        """;

    /// <summary>Le service dont RIG v2 montre à l'agent les chiffres de tout le greffe (Utilisateur.ServiceAbrege.CDG).</summary>
    public const string ServiceTousLesAgents = "CDG";

    /// <summary>Le tableau de bord du jour <paramref name="jour"/> pour l'agent <paramref name="idCompte"/> (soc.Compte.Id).</summary>
    public static async Task<ChiffresAccueil> LireAsync(SqlConnection cn, int idCompte, DateTime jour, CancellationToken ct)
    {
        jour = jour.Date;
        int? agentV2 = null;
        var tous = false;
        await using (var cmd = new SqlCommand("""
            SELECT c.IdV2, s.Abrege FROM soc.Compte AS c LEFT JOIN soc.Service AS s ON s.Id = c.IdService WHERE c.Id = @id;
            """, cn))
        {
            cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idCompte });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                agentV2 = r.IsDBNull(0) ? null : r.GetInt32(0);
                tous = !r.IsDBNull(1) && string.Equals(r.GetString(1).Trim(), ServiceTousLesAgents, StringComparison.OrdinalIgnoreCase);
            }
        }
        // Un agent sans identifiant RIG v2 n'a validé aucune ligne du rapport général : -1 ne désigne personne.
        var agent = agentV2 ?? -1;
        var reglages = await ReglagesAsync(cn, ct);
        int Echelle(string cle, int defaut) => reglages.TryGetValue(cle, out var v) && v > 0 ? v : defaut;

        var familles = new List<ChiffreFamille>();
        foreach (var j in Jauges)
        {
            var validees = await CompterAsync(cn, j.Depuis, agent, jour, ct);
            ChiffreAgentGreffe? reclamations = null, refus = null;
            if (j.Sortie is { } sortie)
            {
                reclamations = await CompterAsync(cn, sortie + " AND l.LRPGN_ETAT_DEMANDE_SORTIE = 'n'", agent, jour, ct);
                refus = await CompterAsync(cn, sortie + " AND l.LRPGN_ETAT_DEMANDE_SORTIE = 'o'", agent, jour, ct);
            }
            familles.Add(new ChiffreFamille(j.Code, j.Libelle, validees.Agent, validees.Greffe, Echelle(j.CleAgent, j.DefautAgent),
                                            Echelle(j.CleGreffe, j.DefautGreffe), j.Tranches, reclamations, refus));
        }

        ChiffreAgentGreffe traites;
        await using (var cmd = Commande(cn, Traites, agent, jour))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            await r.ReadAsync(ct);
            traites = new ChiffreAgentGreffe(r.GetInt32(1), r.GetInt32(0));
        }

        int aTraiter, horsDelai;
        var anciennes = new List<DemandeHorsDelai>();
        await using (var cmd = Commande(cn, ATraiter, agent, jour))
        {
            cmd.Parameters.Add(new SqlParameter("@limite", SqlDbType.DateTime) { Value = jour.AddDays(-ChiffresAccueil.DelaiLegalJours) });
            cmd.Parameters.Add(new SqlParameter("@fenetre", SqlDbType.DateTime) { Value = jour.AddDays(-ChiffresAccueil.JoursRegardes) });
            cmd.Parameters.Add(new SqlParameter("@lendemain", SqlDbType.DateTime) { Value = jour.AddDays(1) });
            cmd.Parameters.Add(new SqlParameter("@plafond", SqlDbType.Int) { Value = ChiffresAccueil.PlafondListe });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            aTraiter = r.GetInt32(0);
            horsDelai = r.IsDBNull(1) ? 0 : r.GetInt32(1);
            await r.NextResultAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var creation = r.GetDateTime(3);
                anciennes.Add(new DemandeHorsDelai(r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetString(2).Trim(), creation, (int)(jour - creation.Date).TotalDays));
            }
        }
        return new ChiffresAccueil(jour, tous, [.. familles], traites, aTraiter, horsDelai, [.. anciennes]);
    }

    private static SqlCommand Commande(SqlConnection cn, string sql, int agent, DateTime jour)
    {
        var cmd = new SqlCommand(sql, cn) { CommandTimeout = (int)LectureAlertes.Delai.TotalSeconds };
        cmd.Parameters.Add(new SqlParameter("@agent", SqlDbType.Int) { Value = agent });
        cmd.Parameters.Add(new SqlParameter("@jour", SqlDbType.DateTime) { Value = jour });
        return cmd;
    }

    /// <summary>Le compte de la requête de RIG v2 <paramref name="depuis"/> pour le greffe, et pour l'agent seul.</summary>
    private static async Task<ChiffreAgentGreffe> CompterAsync(SqlConnection cn, string depuis, int agent, DateTime jour, CancellationToken ct)
    {
        await using var cmd = Commande(cn, "SELECT COUNT(*), ISNULL(SUM(CASE WHEN l.LRPGN_ID_UTLST = @agent THEN 1 ELSE 0 END), 0) " + depuis, agent, jour);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return new ChiffreAgentGreffe(r.GetInt32(1), r.GetInt32(0));
    }

    /// <summary>Les réglages MAXVALUE_* du greffe (PARAMETRAGE de RIG v2, soc.Reglage) ; une valeur qui n'est pas un entier est ignorée.</summary>
    private static async Task<Dictionary<string, int>> ReglagesAsync(SqlConnection cn, CancellationToken ct)
    {
        var lus = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand("SELECT Code, Valeur FROM soc.Reglage WHERE Code LIKE 'MAXVALUE[_]%';", cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            if (!r.IsDBNull(1) && int.TryParse(Convert.ToString(r.GetValue(1), CultureInfo.InvariantCulture)?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
                lus[r.GetString(0).Trim()] = v;
        return lus;
    }
}

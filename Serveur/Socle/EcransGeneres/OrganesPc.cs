namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les organes d'une procedure collective comme RIG v2 les ecrit, pour « Changer le juge-commissaire » (LecteurChangementJuge) et
/// « Changer les organes » (LecteurOrganesPc). Plan « RIG v3 100 % fonctionnel », lot 4, 26/11/2026.
///
/// SOURCE : les fonctions SQL de la base V2, absentes de la base V3 (une recopie ne porte que des tables), refaites ici en
/// sous-requetes sur les organes (pcol.JugeDesigne, pcol.Juge, pcol.MandataireDesigne, pcol.MandataireNomme ; lues dans RIG_DEV le 26/11/2026) :
///   - dbo.ListeJuge(@ID, @Fonction, @FinMission, @AffJusteNom) : les juges de la PC dans la fonction, en mission, separes par
///     « / » ; le nom seul, ou dbo.GetCiviliteNomPrenom(civilite, nom, prenom) ;
///   - dbo.ListeMandataireJudiciaire(@ID, @FinMission, @AffJusteNom) : les mandataires MDJ, RDC, LQJ, LIQ de la PC ;
///   - dbo.GetCiviliteNomPrenom : la civilite (vide pour PM et ND) passee par dbo.FirstUpper (premiere lettre en majuscule, le
///     reste en minuscules ; la V3 ne refait pas le decoupage aux tirets, aucune civilite n'en a), puis nom et prenom.
/// La V2 concatene sans ordre ; la V3 suit l'identifiant de la ligne, pour un texte stable.
/// </summary>
internal static class OrganesPc
{
    /// <summary>La colonne d'un organe qui dit ce qui le porte : la procedure (« PRCLL »), ou la prevention (« PREVE »).</summary>
    internal static string Porteur(string porteur) => porteur == "PREVE" ? "IdPrevention" : "IdProcedure";

    /// <summary>NOMME un juge ou un mandataire dans une procedure ou une prevention (<paramref name="porteur"/>), en mission ; rend sa ligne.</summary>
    internal static Task<int> NommerAsync(GesteEnCours geste, bool juge, int idPersonne, string porteur, int id, string fonction, int ordre, string? mission, DateTime? debut, CancellationToken ct)
        => geste.InsererAsync("pcol.OrganeProcedure", "Id", new Dictionary<string, object?>
        {
            [Porteur(porteur)] = id, [juge ? "IdMagistrat" : "IdMandataireJudiciaire"] = idPersonne, ["FonctionOrgane"] = fonction, ["Ordre"] = ordre, ["TypeMission"] = mission, ["DateDebut"] = debut,
        }, ct);

    /// <summary>dbo.GetCiviliteNomPrenom sur des colonnes civilite, nom, prenom.</summary>
    internal static string CiviliteNomPrenom(string civilite, string nom, string prenom) => $"""
        LTRIM(RTRIM(CASE WHEN {civilite} IN ('PM', 'ND') THEN ''
                         ELSE UPPER(LEFT(LTRIM(RTRIM(ISNULL({civilite}, ''))), 1)) + LOWER(SUBSTRING(LTRIM(RTRIM(ISNULL({civilite}, ''))), 2, 255)) + ' ' END
                    + ISNULL({nom} + ' ', '') + ISNULL({prenom} + ' ', '')))
        """;

    /// <summary>dbo.ListeJuge(p.PRCLL_ID_PRCLL, fonction, 0, justeNom) : les juges EN MISSION de la PC d'alias <paramref name="pc"/>.</summary>
    public static string Juges(string pc, string fonction, bool justeNom) => $"""
        ISNULL(STUFF((SELECT '/' + {(justeNom ? "ISNULL(j.Patronyme, '')" : CiviliteNomPrenom("j.Civilite", "j.Patronyme", "j.Prenom"))}
                      FROM pcol.JugeDesigne AS ej JOIN pcol.Juge AS j ON j.Id = ej.IdMagistrat
                      WHERE ej.IdProcedure = {pc}.Id AND ej.FonctionOrgane = '{fonction}' AND ej.EstMissionTerminee = 0
                      ORDER BY ej.Id FOR XML PATH(''), TYPE).value('.', 'varchar(max)'), 1, 1, ''), '')
        """;

    /// <summary>dbo.ListeMandataireJudiciaire(p.PRCLL_ID_PRCLL, 0, 0) : les mandataires en mission de la PC d'alias <paramref name="pc"/>.</summary>
    public static string Mandataires(string pc) => MandatairesEnFonction(pc, "'MDJ', 'RDC', 'LQJ', 'LIQ'");

    /// <summary>
    /// Les mandataires en mission de la PC d'alias <paramref name="pc"/> dans les fonctions <paramref name="fonctions"/> (liste SQL
    /// de codes entre quotes), memes noms et meme separateur que <see cref="Mandataires"/>. « Clôture » (lot 20) n'y prend que les
    /// liquidateurs : ListeMandatairesPC_PCFiltre("LIQ", false) (PROC_CLOT, OPE_SELECT_PC.cs:525-542, :624-626).
    /// </summary>
    public static string MandatairesEnFonction(string pc, string fonctions) => $"""
        ISNULL(STUFF((SELECT '/' + {CiviliteNomPrenom("mp.Civilite", "mp.Denomination", "mp.ComplementDenomination")}
                      FROM pcol.MandataireDesigne AS g JOIN pcol.MandataireNomme AS mp ON mp.Id = g.IdMandataireJudiciaire
                      WHERE g.IdProcedure = {pc}.Id AND g.FonctionOrgane IN ({fonctions}) AND g.EstMissionTerminee = 0
                      ORDER BY g.Id FOR XML PATH(''), TYPE).value('.', 'varchar(max)'), 1, 1, ''), '')
        """;
}

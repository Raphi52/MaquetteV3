using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// Ce que le moteur lirait du flux MAINTENANT : l'empreinte de sa ligne v2.DEMAT_DCA (<see cref="EmpreinteFlux"/>) et celle de ses pieces
/// (<see cref="EmpreintePieces"/>). <see cref="PiecesNonVerifiees"/> non nul : les pieces n'ont pas pu etre listees (partage injoignable,
/// racine non reglee), avec la raison -- leur empreinte ne dit alors rien.
/// </summary>
public sealed record EtatDuFlux(string EmpreinteFlux, string EmpreintePieces, string? PiecesNonVerifiees);

/// <summary>Une ligne de soc.AnalyseDepot (SOC-026), telle qu'en base.</summary>
public sealed record AnalyseStockee(int Id, int IdFlux, string VersionMoteur, string EmpreinteFlux, string EmpreintePieces, string Etat, string? Raison,
                                   string? Synthese, string? TexteReclamation, string? Resultats, string LanceePar, DateTime DebutLe, DateTime? FinLe);

/// <summary>
/// LE STOCKAGE DES ANALYSES DES DCA ET DES AVIS DES GREFFIERS (tables soc.AnalyseDepot et soc.AvisAnalyseDepot, migration SOC-026 ; lot 4
/// du plan-d1e0a60a). Il n'ecrit QUE dans ces deux tables ; la ligne v2.DEMAT_DCA ne se lit que par LectureV2 (Rangee), qui refuse tout
/// ordre qui ecrit.
///
///   - L'EMPREINTE du flux (<see cref="EtatDuFluxAsync"/>) : la ligne v2.DEMAT_DCA telle que le moteur la lit (FluxDca.De : ce que le flux
///     declare et ses noms de fichiers) et son JSON INPI (DMTDCA_XMLT), puis la liste de ses pieces (nom, taille, date, la meme liste que
///     LecturePdf). Les colonnes de suivi de RIG v2 (DMTDCA_ETAT_TRAITEMENT, DMTDCA_JSON_IA, archivage...) n'y entrent pas : valider le
///     depot ou passer le traitement IA de RIG v2 ne perime pas l'analyse.
///   - LE LANCEMENT (<see cref="OuvrirAsync"/>) : une seule analyse en cours par flux, sous verrou de la plage du flux (et l'index unique
///     UX_AnalyseDepot_EnCours en dernier recours) ; une seconde demande rend celle-ci. Sans « forcer », une derniere analyse finie, de la
///     version du moteur du serveur et dont les empreintes n'ont pas change, est rendue telle quelle (cadrage : « la seconde demande rend
///     l'analyse en cours ou la derniere, sans doublon »). Une analyse restee en cours au-dela du delai d'abandon (serveur arrete en route)
///     est fermee « Impossible » avant d'en lancer une autre.
///   - LA FIN (<see cref="TerminerAsync"/>, <see cref="ImpossibleAsync"/>) : seulement sur une analyse encore en cours.
///   - LA PEREMPTION (<see cref="Peremption"/>) : une analyse est perimee si une plus recente du flux existe, ou si l'empreinte de sa ligne ou
///     de ses pieces a change ; si les pieces ne peuvent pas etre listees, c'est « on ne sait pas » (nul), jamais un faux « a jour ».
///   - L'AVIS (<see cref="DonnerAvisAsync"/>) : le nouvel avis sur un controle remplace le precedent (RemplaceLe), qui reste en base.
/// </summary>
public static class StockageAnalyses
{
    /// <summary>Le JSON des resultats : celui des reponses du serveur (noms en camelCase, enums en texte), relu tel quel par l'ecran.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Longueur de soc.AvisAnalyseDepot.Commentaire.</summary>
    public const int LongueurCommentaire = 1000;

    public const string EnCours = nameof(EtatAnalyse.EnCours), Finie = nameof(EtatAnalyse.Finie), Impossible = nameof(EtatAnalyse.Impossible);

    // ------------------------------------------------------------------------------------------------------------------------------
    // L'EMPREINTE DU FLUX
    // ------------------------------------------------------------------------------------------------------------------------------

    private const string RequeteFlux = "SELECT m.* FROM v2.DEMAT_DCA AS m WHERE m.DMTDCA_ID_DMTDCA = @flux";

    /// <summary>L'etat present du flux <paramref name="idFlux"/> ; null si aucune ligne v2.DEMAT_DCA ne porte cet identifiant.</summary>
    public static async Task<EtatDuFlux?> EtatDuFluxAsync(SqlConnection baseGreffe, OptionsPieces pieces, string codeGreffe, int idFlux, CancellationToken ct)
    {
        if ((await Rangee.ToutesAsync(baseGreffe, RequeteFlux, ct, new SqlParameter("@flux", idFlux))).FirstOrDefault() is not { } ligne) return null;
        var (empreintePieces, nonVerifiees) = EtatDesPieces(pieces, codeGreffe, idFlux);
        return new EtatDuFlux(EmpreinteLigne(ligne), empreintePieces, nonVerifiees);
    }

    /// <summary>L'empreinte de la ligne v2.DEMAT_DCA du flux <paramref name="idFlux"/>, null s'il n'existe pas.</summary>
    public static async Task<string?> EmpreinteFluxAsync(SqlConnection baseGreffe, int idFlux, CancellationToken ct)
        => (await Rangee.ToutesAsync(baseGreffe, RequeteFlux, ct, new SqlParameter("@flux", idFlux))).FirstOrDefault() is { } ligne ? EmpreinteLigne(ligne) : null;

    private static string EmpreinteLigne(Rangee ligne) => Sha256(JsonSerializer.Serialize(FluxDca.De(ligne), Json) + "\n" + ligne.T("DMTDCA_XMLT"));

    /// <summary>
    /// L'empreinte des pieces du flux sur le partage (nom relatif, taille, date de chaque piece) et, si elles n'ont pas pu etre listees,
    /// pourquoi. Un dossier du flux absent est un etat sur (« dossier absent ») ; un dossier du GREFFE absent dit un partage injoignable.
    /// </summary>
    public static (string Empreinte, string? NonVerifiees) EtatDesPieces(OptionsPieces options, string codeGreffe, int idFlux)
    {
        var dossierGreffe = options.DossierDuGreffe(codeGreffe);
        if (dossierGreffe is null) return (Sha256("racine non réglée"), $"pièces non vérifiées : racine des pièces {options.OrigineRacine}");
        try
        {
            if (!Directory.Exists(dossierGreffe))
                return (Sha256("partage injoignable"), $"pièces non vérifiées : dossier du greffe absent ou partage injoignable ({dossierGreffe})");
            var dossier = OptionsPieces.DossierDuFlux(dossierGreffe, idFlux);
            if (!Directory.Exists(dossier)) return (Sha256("dossier absent"), null);
            var lignes = LecturePdf.PiecesDuDossier(dossier).Select(f =>
            {
                var i = new FileInfo(f);
                return $"{Path.GetRelativePath(dossier, f)}|{i.Length}|{i.LastWriteTimeUtc:O}";
            });
            return (Sha256("pièces\n" + string.Join("\n", lignes)), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return (Sha256("dossier illisible"), $"pièces non vérifiées : dossier des pièces illisible ({ex.Message})");
        }
    }

    private static string Sha256(string texte) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texte)));

    // ------------------------------------------------------------------------------------------------------------------------------
    // LA LECTURE
    // ------------------------------------------------------------------------------------------------------------------------------

    private const string Colonnes = "Id, IdFlux, VersionMoteur, EmpreinteFlux, EmpreintePieces, Etat, Raison, Synthese, TexteReclamation, Resultats, LanceePar, DebutLe, FinLe";

    private static AnalyseStockee Ligne(SqlDataReader r) => new(
        r.GetInt32(0), r.GetInt32(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
        r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8),
        r.IsDBNull(9) ? null : r.GetString(9), r.GetString(10), r.GetDateTime(11), r.IsDBNull(12) ? null : r.GetDateTime(12));

    private static async Task<AnalyseStockee?> UneAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddRange(p);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Ligne(r) : null;
    }

    private static SqlParameter Entier(string nom, int valeur) => new(nom, SqlDbType.Int) { Value = valeur };

    /// <summary>L'analyse <paramref name="id"/> de la base, null si elle n'existe pas.</summary>
    public static Task<AnalyseStockee?> ParIdAsync(SqlConnection cn, int id, CancellationToken ct)
        => UneAsync(cn, null, $"SELECT {Colonnes} FROM soc.AnalyseDepot WHERE Id = @id;", ct, Entier("@id", id));

    /// <summary>La derniere analyse du flux, null s'il n'a jamais ete analyse.</summary>
    public static Task<AnalyseStockee?> DerniereAsync(SqlConnection cn, int idFlux, CancellationToken ct)
        => UneAsync(cn, null, $"SELECT TOP (1) {Colonnes} FROM soc.AnalyseDepot WHERE IdFlux = @flux ORDER BY Id DESC;", ct, Entier("@flux", idFlux));

    /// <summary>Les identifiants des controles de l'analyse (ResultatControle.Id) ; vide en cours, ou sans resultat.</summary>
    public static IReadOnlySet<string> Controles(AnalyseStockee a)
    {
        if (a.Resultats is null) return new HashSet<string>();
        using var d = JsonDocument.Parse(a.Resultats);
        return d.RootElement.EnumerateArray().Select(e => e.GetProperty("id").GetString()).OfType<string>().ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Perimee ? Voir l'en-tete. <paramref name="plusRecente"/> : l'identifiant d'une analyse plus recente du meme flux, s'il y en a.</summary>
    public static (bool? Perimee, string? Raison) Peremption(AnalyseStockee a, EtatDuFlux maintenant, int? plusRecente)
    {
        if (plusRecente is { } id) return (true, $"une analyse plus récente du flux existe (n° {id})");
        if (a.EmpreinteFlux != maintenant.EmpreinteFlux)
            return (true, "le flux a changé depuis l'analyse : sa ligne v2.DEMAT_DCA (ce qu'il déclare, ses fichiers, son JSON INPI) n'est plus la même");
        if (maintenant.PiecesNonVerifiees is { } raison) return (null, raison);
        if (a.EmpreintePieces != maintenant.EmpreintePieces)
            return (true, "les pièces du flux ont changé depuis l'analyse (pièce ajoutée, retirée ou remplacée)");
        return (false, null);
    }

    /// <summary>L'analyse telle que l'ecran la recoit : sa peremption au regard de <paramref name="maintenant"/>, et ses avis qui font foi.</summary>
    public static async Task<AnalyseEnregistree> EnregistreeAsync(SqlConnection cn, AnalyseStockee a, EtatDuFlux maintenant, CancellationToken ct)
    {
        int? plusRecente;
        await using (var cmd = new SqlCommand("SELECT MAX(Id) FROM soc.AnalyseDepot WHERE IdFlux = @flux AND Id > @id;", cn))
        {
            cmd.Parameters.Add(Entier("@flux", a.IdFlux));
            cmd.Parameters.Add(Entier("@id", a.Id));
            plusRecente = await cmd.ExecuteScalarAsync(ct) is int n ? n : null;
        }
        var (perimee, raison) = Peremption(a, maintenant, plusRecente);
        JsonElement? resultats = null;
        if (a.Resultats is not null)
        {
            using var d = JsonDocument.Parse(a.Resultats);
            resultats = d.RootElement.Clone();
        }
        return new AnalyseEnregistree(a.Id, a.IdFlux, a.VersionMoteur, a.Etat, a.Raison, a.Synthese, a.TexteReclamation, resultats, a.LanceePar,
                                      a.DebutLe, a.FinLe, perimee, raison, await AvisAsync(cn, a.Id, ct));
    }

    /// <summary>Les avis qui font foi sur les controles de l'analyse, avec le nombre d'avis qu'ils ont remplaces.</summary>
    public static async Task<IReadOnlyList<AvisControle>> AvisAsync(SqlConnection cn, int idAnalyse, CancellationToken ct)
    {
        var avis = new List<AvisControle>();
        await using var cmd = new SqlCommand("""
            SELECT a.Controle, a.DAccord, a.Commentaire, a.Agent, a.NomAgent, a.DonneLe,
                   (SELECT COUNT(*) FROM soc.AvisAnalyseDepot AS p WHERE p.IdAnalyse = a.IdAnalyse AND p.Controle = a.Controle AND p.RemplaceLe IS NOT NULL)
            FROM soc.AvisAnalyseDepot AS a
            WHERE a.IdAnalyse = @a AND a.RemplaceLe IS NULL
            ORDER BY a.Controle;
            """, cn);
        cmd.Parameters.Add(Entier("@a", idAnalyse));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            avis.Add(new AvisControle(r.GetString(0), r.GetBoolean(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetString(3), r.GetString(4),
                                      r.GetDateTime(5), r.GetInt32(6)));
        return avis;
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LE LANCEMENT ET LA FIN
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Ouvre une analyse du flux, ou rend celle qui tient deja (voir l'en-tete, « LE LANCEMENT ») : <c>Nouvelle</c> vrai = une ligne
    /// « EnCours » vient d'etre ecrite, a l'appelant de lancer le moteur.
    /// </summary>
    public static async Task<(AnalyseStockee Analyse, bool Nouvelle)> OuvrirAsync(SqlConnection cn, int idFlux, EtatDuFlux etat, string agent, bool forcer,
                                                                               TimeSpan abandon, CancellationToken ct)
    {
        try { return await OuvrirSousVerrouAsync(cn, idFlux, etat, agent, forcer, abandon, ct); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            // Une autre demande du meme flux a ecrit son « EnCours » entre-temps (l'index unique l'a arretee ici) : c'est elle qu'on rend.
            return (await DerniereAsync(cn, idFlux, ct) ?? throw new InvalidOperationException($"analyse du flux {idFlux} : doublon refusé puis introuvable", ex), false);
        }
    }

    private static async Task<(AnalyseStockee, bool)> OuvrirSousVerrouAsync(SqlConnection cn, int idFlux, EtatDuFlux etat, string agent, bool forcer,
                                                                           TimeSpan abandon, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        // UPDLOCK + HOLDLOCK sur la plage du flux (IX_AnalyseDepot_Flux) : deux demandes du meme flux passent l'une apres l'autre.
        var derniere = await UneAsync(cn, tx, $"SELECT TOP (1) {Colonnes} FROM soc.AnalyseDepot WITH (UPDLOCK, HOLDLOCK) WHERE IdFlux = @flux ORDER BY Id DESC;",
                                      ct, Entier("@flux", idFlux));
        if (derniere is { Etat: EnCours })
        {
            // En cours depuis moins que le delai d'abandon : c'est elle. Au-dela, le serveur qui la faisait s'est arrete : elle est fermee.
            await using var fermer = new SqlCommand("""
                UPDATE soc.AnalyseDepot SET Etat = 'Impossible', FinLe = SYSDATETIME(),
                       Raison = CONCAT(N'analyse interrompue : restée en cours plus de ', @minutes, N' minutes (serveur arrêté pendant l''analyse ?)')
                WHERE Id = @id AND Etat = 'EnCours' AND DebutLe < DATEADD(SECOND, -@secondes, SYSDATETIME());
                """, cn, tx);
            fermer.Parameters.Add(Entier("@id", derniere.Id));
            fermer.Parameters.Add(Entier("@secondes", (int)abandon.TotalSeconds));
            fermer.Parameters.Add(Entier("@minutes", (int)abandon.TotalMinutes));
            if (await fermer.ExecuteNonQueryAsync(ct) == 0)
            {
                await tx.CommitAsync(ct);
                return (derniere, false);
            }
        }
        else if (!forcer && derniere is { Etat: Finie } d && d.VersionMoteur == MoteurAnalyse.Version
                 && d.EmpreinteFlux == etat.EmpreinteFlux && d.EmpreintePieces == etat.EmpreintePieces && etat.PiecesNonVerifiees is null)
        {
            await tx.CommitAsync(ct);
            return (d, false);
        }

        var nouvelle = await UneAsync(cn, tx, $"""
            INSERT INTO soc.AnalyseDepot (IdFlux, VersionMoteur, EmpreinteFlux, EmpreintePieces, Etat, LanceePar)
            OUTPUT {string.Join(", ", Colonnes.Split(", ").Select(c => "INSERTED." + c))}
            VALUES (@flux, @version, @flux_e, @pieces_e, 'EnCours', @agent);
            """, ct, Entier("@flux", idFlux), new SqlParameter("@version", SqlDbType.NVarChar, 20) { Value = MoteurAnalyse.Version },
            new SqlParameter("@flux_e", SqlDbType.NChar, 64) { Value = etat.EmpreinteFlux }, new SqlParameter("@pieces_e", SqlDbType.NChar, 64) { Value = etat.EmpreintePieces },
            new SqlParameter("@agent", SqlDbType.NVarChar, 35) { Value = agent });
        await tx.CommitAsync(ct);
        return (nouvelle!, true);
    }

    /// <summary>
    /// Ecrit ce que le moteur a rendu sur l'analyse <paramref name="id"/>, si elle est encore en cours. Une analyse « Finie » sans synthese ou
    /// « Impossible » sans raison est enregistree « Impossible » avec ce defaut nomme : jamais un etat muet. Faux si elle n'etait plus en cours.
    /// </summary>
    public static async Task<bool> TerminerAsync(SqlConnection cn, int id, Analyse analyse, CancellationToken ct)
    {
        (string Etat, string? Raison, string? Synthese, string? Texte) fin = analyse switch
        {
            { Etat: EtatAnalyse.Finie, Synthese: { } s } => (Finie, null, s.ToString(), analyse.TexteReclamation),
            { Etat: EtatAnalyse.Impossible } => (Impossible, string.IsNullOrWhiteSpace(analyse.Raison) ? "le moteur n'a pas donné de raison" : analyse.Raison, null, null),
            _ => (Impossible, $"le moteur a rendu une analyse « {analyse.Etat} » sans synthèse", null, null),
        };
        return await EcrireFinAsync(cn, id, fin.Etat, fin.Raison, fin.Synthese, fin.Texte, JsonSerializer.Serialize(analyse.Resultats, Json),
                                    analyse.VersionMoteur, ct);
    }

    /// <summary>L'analyse <paramref name="id"/>, encore en cours, devient « Impossible » avec <paramref name="raison"/> (erreur du moteur,
    /// arret du serveur). Faux si elle n'etait plus en cours.</summary>
    public static Task<bool> ImpossibleAsync(SqlConnection cn, int id, string raison, CancellationToken ct)
        => EcrireFinAsync(cn, id, Impossible, raison, null, null, null, null, ct);

    private static async Task<bool> EcrireFinAsync(SqlConnection cn, int id, string etat, string? raison, string? synthese, string? texte, string? resultats,
                                                   string? version, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            UPDATE soc.AnalyseDepot
            SET Etat = @etat, Raison = @raison, Synthese = @synthese, TexteReclamation = @texte, Resultats = @resultats,
                VersionMoteur = COALESCE(@version, VersionMoteur), FinLe = SYSDATETIME()
            WHERE Id = @id AND Etat = 'EnCours';
            """, cn);
        cmd.Parameters.Add(Entier("@id", id));
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.NVarChar, 10) { Value = etat });
        cmd.Parameters.Add(new SqlParameter("@raison", SqlDbType.NVarChar, -1) { Value = (object?)raison ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@synthese", SqlDbType.NVarChar, 12) { Value = (object?)synthese ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@texte", SqlDbType.NVarChar, -1) { Value = (object?)texte ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@resultats", SqlDbType.NVarChar, -1) { Value = (object?)resultats ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@version", SqlDbType.NVarChar, 20) { Value = (object?)version ?? DBNull.Value });
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // L'AVIS DU GREFFIER
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Enregistre l'avis de <paramref name="agent"/> sur le controle <paramref name="controle"/> de l'analyse <paramref name="idAnalyse"/> :
    /// l'avis precedent sur ce controle est marque remplace (il reste en base), le nouveau fait foi. Les avis d'une meme analyse s'ecrivent
    /// l'un apres l'autre (verrou de sa ligne). Les refus (controle inconnu, analyse perimee) sont juges avant, par la route.
    /// </summary>
    public static async Task DonnerAvisAsync(SqlConnection cn, int idAnalyse, string controle, bool dAccord, string? commentaire, Appelant agent, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using (var cmd = new SqlCommand("""
            SELECT Id FROM soc.AnalyseDepot WITH (UPDLOCK, ROWLOCK) WHERE Id = @a;
            UPDATE soc.AvisAnalyseDepot SET RemplaceLe = SYSDATETIME() WHERE IdAnalyse = @a AND Controle = @c AND RemplaceLe IS NULL;
            INSERT INTO soc.AvisAnalyseDepot (IdAnalyse, Controle, DAccord, Commentaire, IdCompte, Agent, NomAgent)
            VALUES (@a, @c, @accord, @commentaire, @compte, @agent, @nom);
            """, cn, tx))
        {
            cmd.Parameters.Add(Entier("@a", idAnalyse));
            cmd.Parameters.Add(new SqlParameter("@c", SqlDbType.NVarChar, 80) { Value = controle });
            cmd.Parameters.Add(new SqlParameter("@accord", SqlDbType.Bit) { Value = dAccord });
            cmd.Parameters.Add(new SqlParameter("@commentaire", SqlDbType.NVarChar, LongueurCommentaire) { Value = string.IsNullOrWhiteSpace(commentaire) ? DBNull.Value : commentaire.Trim() });
            cmd.Parameters.Add(Entier("@compte", agent.Id));
            cmd.Parameters.Add(new SqlParameter("@agent", SqlDbType.NVarChar, 35) { Value = agent.CompteWindows });
            cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.NVarChar, 80) { Value = agent.NomAffiche.Length <= 80 ? agent.NomAffiche : agent.NomAffiche[..80] });
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }
}

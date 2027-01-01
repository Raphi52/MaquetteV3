using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Impression;

/// <summary>
/// SED-004 -- ACCUMULER DES DOCUMENTS DANS UNE FILE ET L'IMPRIMER EN UNE FOIS (lot 13 du plan-78e3a1ea). Une « file » est un lot differe de RIG v2
/// (edi.FileImpression, EstDirecte = 0) et son groupe d'impression OUVERT (edi.Impression, FinieLe NULL) : les editions a imprimer y
/// s'accumulent (DMNED_NUM_GROUPE), puis la file est cloturee et part en un seul envoi.
///
/// SOURCES (ancien RIG) :
///   - LES FILES : MetierEdtDiff.GetLotEdtActifs (PROC_EDT_DIFF\Metier\MetierEdtDiff.cs:19-24) -- la requete meme de l'ecran « Éditions
///     différées » de la V3 (LecteurEditionsDifferees.Requete et .RequeteDocuments), reprise ici telle quelle, sans copie.
///   - ACCUMULER : la validation du tableau des editions, TableauEditionLot2Parametre._creerNumGroupe (:447-506) pour un lot differe -- le groupe
///     en cours du lot (GroupeImpression.GetGroupeImpressionEnCoursParLot, :63-71 : phase I, date de fin vide, le plus recent), cree s'il n'y en a
///     pas (GroupeImpression.CreateGroupeImpression, :331-357 et :376-386 : un GUID, phase I, le lot, la date de debut, l'imprimante de l'edition
///     a defaut celle du lot) ; l'edition y entre, a imprimer, sans numero d'ordre (DMNED_NUM_ORDRE_GROUPE NULL pour un lot differe, :497-499).
///     Une edition sans impression n'entre dans aucun groupe (:454-457).
///   - IMPRIMER LA FILE : la cloture de « Éditions différées » (OPE_EDT_DIFF_LOT, OPE_LISTE_LOT.Cloturer, MetierEdtDiff.Cloturer) -- celle de
///     l'ecrivain de l'ecran de la V3 (EcrivainEditionsDifferees, « Clôturer le lot », joue ICI dans la meme transaction, sans copie : une
///     imprimante, les documents barres retires, phase P et date de fin) -- precedee des regles de la file d'Amitel (_ClotureAutorisee, :79-96),
///     puis l'IMPRESSION par le service de la V3 (ImprimeurGroupes) au lieu d'attendre celui de RIG v2.
/// CONTROLES de la mise en file, avant toute ecriture : un lot connu, actif (la liste des lots de RIG v2 : CboUtilisableEnSaisie = LOT_ACTIF) et
/// differe ; au moins une edition ; chaque edition existe, n'est ni deja dans un groupe, ni en cours de traitement (phase en T), ni emise.
/// </summary>
internal static class FilesDifferees
{
    /// <summary>Le libelle des gestes au journal (l'ecran « Impressions »).</summary>
    internal const string GesteMettre = "Mettre en file", GesteImprimer = "Imprimer la file";

    /// <summary>Le prefixe des files reservees a Amitel (GroupeImpression.PREFIXE_LOT_AMITEL, :147).</summary>
    internal const string PrefixeAmitel = "AMI";

    // ------------------------------------------------------------------ lecture

    /// <summary>Les files ouvertes (la requete de « Éditions différées »), le detail de chacune, les lots ou accumuler et les imprimantes logiques.</summary>
    internal static async Task<FilesImpression> LireAsync(SqlConnection cn, int plafond, CancellationToken ct)
    {
        var files = new List<FileImpression>();
        var lots = new List<(string Groupe, string Lot, string Imprimante, DateTime? Debut, int Documents, int Barres)>();
        await using (var cmd = new SqlCommand(LecteurEditionsDifferees.Requete.Replace("/*groupe*/", "", StringComparison.Ordinal), cn))
        {
            cmd.Parameters.AddWithValue("@plafond", plafond);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                lots.Add((Texte(r, "NumeroGroupe"), Texte(r, "Lot"), Texte(r, "NomImprimante"),
                          r["DebuteeLe"] is DateTime d ? d : null, Convert.ToInt32(r["NB"], CultureInfo.InvariantCulture),
                          r["NonImprimes"] is DBNull ? 0 : Convert.ToInt32(r["NonImprimes"], CultureInfo.InvariantCulture)));
        }
        var detail = new Dictionary<string, List<DocumentEnFile>>(StringComparer.Ordinal);
        var produits = await ProduitsAsync(cn, ct);
        await using (var cmd = new SqlCommand(LecteurEditionsDifferees.RequeteDocuments.Replace("/*document*/", "", StringComparison.Ordinal), cn))
        {
            cmd.Parameters.AddWithValue("@plafond", plafond);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var id = Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture);
                var libelle = Texte(r, "LibelleDocument");
                int? exemplaires = r["NombreExemplaires"] is DBNull ? null : Convert.ToInt32(r["NombreExemplaires"], CultureInfo.InvariantCulture);
                var groupe = Texte(r, "NumeroGroupe");
                if (!detail.TryGetValue(groupe, out var liste)) detail[groupe] = liste = [];
                liste.Add(new DocumentEnFile(id, libelle.Length > 0 ? libelle : $"Document {id}", Texte(r, "NomDestinataire"), exemplaires,
                                             r["EstImprimee"] is not bool b || b, produits.Contains(id), Texte(r, "Etat")));
            }
        }
        foreach (var l in lots)
            files.Add(new FileImpression(l.Groupe, l.Lot, l.Imprimante, l.Debut, l.Documents, l.Barres, [.. detail.GetValueOrDefault(l.Groupe) ?? []]));
        return new FilesImpression([.. files], [.. await ListeAsync(cn, "SELECT Nom FROM edi.FileImpression WHERE Genre = N'Lot' AND EstActive = 1 AND EstDirecte = 0 ORDER BY Nom", ct)],
                                   [.. await ListeAsync(cn, "SELECT IMPED_NOM_LOGIQUE FROM v2.IMPRIMANTE_EDITION ORDER BY IMPED_NOM_LOGIQUE", ct)]);
    }

    /// <summary>Les editions des files ouvertes qui ont deja leur document.</summary>
    private static async Task<HashSet<int>> ProduitsAsync(SqlConnection cn, CancellationToken ct)
    {
        var ids = new HashSet<int>();
        await using var cmd = new SqlCommand("""
            SELECT e.Id FROM edi.Edition AS e JOIN edi.Impression AS g ON g.NumeroGroupe = e.NumeroGroupe
            WHERE g.FinieLe IS NULL AND e.NumeroDocument IS NOT NULL
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    private static async Task<List<string>> ListeAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        var valeurs = new List<string>();
        await using var cmd = new SqlCommand(sql, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) if (!r.IsDBNull(0) && r.GetString(0).Trim() is { Length: > 0 } v) valeurs.Add(v);
        return valeurs;
    }

    private static string Texte(SqlDataReader r, string colonne) => r[colonne] is DBNull or null ? "" : Convert.ToString(r[colonne], CultureInfo.InvariantCulture)!.Trim();

    // ------------------------------------------------------------------ accumuler

    /// <summary>Range les editions de <paramref name="demande"/> dans la file ouverte de son lot (le groupe en cours, cree s'il le faut).</summary>
    internal static async Task<IssueGeste> MettreEnFileAsync(GesteEnCours geste, MiseEnFile demande, CancellationToken ct)
    {
        var nomLot = (demande.Lot ?? "").Trim();
        if (nomLot.Length == 0) return IssueGeste.Refuser("Choisissez le lot où accumuler les documents : rien n'est mis en file.");
        string lot, imprimanteLot;
        bool direct, actif;
        await using (var r = await geste.LireAsync("""
            SELECT Nom, ISNULL(EstDirecte, 0), EstActive, ISNULL(NomImprimante, N'') FROM edi.FileImpression WHERE Genre = N'Lot' AND Nom = @l
            """, ct, new SqlParameter("@l", nomLot)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser($"Le lot « {nomLot} » n'existe pas dans le greffe : rien n'est mis en file.");
            (lot, direct, actif, imprimanteLot) = (r.GetString(0).Trim(), r.GetBoolean(1), r.GetBoolean(2), r.GetString(3).Trim());
        }
        if (direct) return IssueGeste.Refuser($"Le lot « {lot} » imprime en direct : il n'accumule pas de documents. Choisissez une file différée.");
        if (!actif) return IssueGeste.Refuser($"Le lot « {lot} » n'est pas actif : la liste des lots de RIG v2 ne le propose pas.");
        var ids = (demande.Editions ?? []).Distinct().ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune édition choisie : rien n'est mis en file.");

        var editions = new List<(int Id, string Libelle, string Imprimante)>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var id in ids)
        {
            await using var r = await geste.LireAsync("""
                SELECT ISNULL(e.LibelleDocument, ''), ISNULL(e.Etat, ''), ISNULL(e.NumeroGroupe, ''),
                       ISNULL((SELECT l.Nom FROM edi.FileImpression AS l WHERE l.Id = g.IdFileImpression), N''), ISNULL(e.NomImprimante, '')
                FROM edi.Edition AS e WITH (UPDLOCK, ROWLOCK) LEFT JOIN edi.Impression AS g ON g.NumeroGroupe = e.NumeroGroupe
                WHERE e.Id = @id
                """, ct, new SqlParameter("@id", id));
            var cle = id.ToString(CultureInfo.InvariantCulture);
            if (!await r.ReadAsync(ct)) { erreurs.Add(IssueGeste.Ligne(cle, $"L'édition {id} n'existe pas dans la base du greffe.")); continue; }
            var libelle = r.GetString(0).Trim() is { Length: > 0 } l ? l : $"Édition {id}";
            var phase = r.GetString(1).Trim().ToUpperInvariant();
            if (r.GetString(2).Trim().Length > 0)
                erreurs.Add(IssueGeste.Ligne(cle, $"« {libelle} » est déjà dans un groupe d'impression{(r.GetString(3).Trim() is { Length: > 0 } dans ? $" (lot {dans})" : "")} : elle n'entre pas dans une autre file."));
            else if (phase.EndsWith('T'))
                erreurs.Add(IssueGeste.Ligne(cle, $"« {libelle} » est en cours de traitement ({EditionsV2.Phase(phase)}) : elle n'entre pas dans une file."));
            else if (phase == PhasesImpression.Emis)
                erreurs.Add(IssueGeste.Ligne(cle, $"« {libelle} » est émise : elle n'entre plus dans une file (rééditez-la depuis « Documents produits »)."));
            else editions.Add((id, libelle, r.GetString(4).Trim()));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} éditions n'entrent pas dans la file : rien n'est mis en file.", erreurs);

        var traces = new List<TraceGeste>();
        var (groupe, cree) = await GroupeOuvertAsync(geste, lot, editions.Select(e => e.Imprimante).FirstOrDefault(i => i.Length > 0) ?? imprimanteLot, ct);
        if (cree)
            traces.Add(new TraceGeste("demande", ImprimeurGroupes.Borne($"la file du lot {lot}", 120), groupe, "a cree", null,
                                      new { Lot = lot, Phase = PhasesImpression.Libelle(PhasesImpression.Initial) }));
        foreach (var e in editions)
        {
            await geste.EcrireAsync("""
                UPDATE edi.Edition SET NomFile = @l, EstImprimee = 1, NumeroGroupe = @g, OrdreGroupe = NULL
                WHERE Id = @id
                """, ct, new SqlParameter("@l", lot), new SqlParameter("@g", groupe), new SqlParameter("@id", e.Id));
            traces.Add(new TraceGeste("demande", ImprimeurGroupes.Borne($"l'édition « {e.Libelle} »", 120), e.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                                      new { File = "" }, new { File = lot, Groupe = groupe }));
        }
        var n = editions.Count;
        return IssueGeste.Ecrit((n > 1 ? $"{n} éditions mises dans la file {lot}" : $"« {editions[0].Libelle} » mise dans la file {lot}")
                                + (cree ? " (file ouverte pour l'occasion)." : "."), [groupe], [.. traces]);
    }

    /// <summary>Le groupe en cours du lot <paramref name="lot"/> (GetGroupeImpressionEnCoursParLot), ou un groupe cree (CreateGroupeImpression).</summary>
    internal static async Task<(string Groupe, bool Cree)> GroupeOuvertAsync(GesteEnCours geste, string lot, string imprimante, CancellationToken ct)
    {
        int file;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) l.Id, g.NumeroGroupe FROM edi.FileImpression AS l
            LEFT JOIN edi.Impression AS g WITH (UPDLOCK, HOLDLOCK) ON g.IdFileImpression = l.Id AND g.Etat = N'I' AND g.FinieLe IS NULL
            WHERE l.Genre = N'Lot' AND l.Nom = @l ORDER BY g.DebuteeLe DESC
            """, ct, new SqlParameter("@l", lot)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidDataException($"Le lot « {lot} » n'existe pas dans le greffe : rien n'y entre.");
            if (!r.IsDBNull(1)) return (r.GetString(1).Trim(), false);
            file = r.GetInt32(0);
        }
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        await geste.EcrireAsync("INSERT INTO edi.Impression (NumeroGroupe, IdFileImpression, DebuteeLe, NomImprimante) VALUES (@g, @f, @d, @i)", ct, new SqlParameter("@g", numero),
            new SqlParameter("@f", file), new SqlParameter("@d", geste.Maintenant), new SqlParameter("@i", imprimante.Length == 0 ? DBNull.Value : imprimante));
        return (numero, true);
    }

    // ------------------------------------------------------------------ imprimer en une fois

    /// <summary>Cloture la file du groupe <paramref name="demande"/> (regles de RIG v2) puis l'IMPRIME en un seul envoi.</summary>
    internal static async Task<IssueGeste> ImprimerAsync(GesteEnCours geste, string codeGreffe, ImpressionFile demande, ImprimeurGroupes.Contexte contexte,
                                                         CancellationToken ct)
    {
        var groupe = (demande.Groupe ?? "").Trim();
        if (groupe.Length == 0) return IssueGeste.Refuser("Choisissez la file à imprimer : rien n'est imprimé.");
        var saisie = (demande.Imprimante ?? "").Trim();
        string lot = "", imprimanteGroupe = "";
        await using (var r = await geste.LireAsync("""
            SELECT ISNULL(l.Nom, N''), ISNULL(g.NomImprimante, N'') FROM edi.Impression AS g LEFT JOIN edi.FileImpression AS l ON l.Id = g.IdFileImpression WHERE g.NumeroGroupe = @g
            """, ct, new SqlParameter("@g", groupe)))
            if (await r.ReadAsync(ct)) (lot, imprimanteGroupe) = (r.GetString(0).Trim(), r.GetString(1).Trim());

        // La file d'Amitel (_ClotureAutorisee) : un agent d'Amitel, et pas l'imprimante d'Amitel.
        if (lot.StartsWith(PrefixeAmitel, StringComparison.OrdinalIgnoreCase))
        {
            if (!geste.Agent.EstAmitel) return IssueGeste.Refuser(MessagesImpression.FileAmitel);
            var imprimante = saisie.Length > 0 ? saisie : imprimanteGroupe;
            await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.IMPRIMANTE_EDITION WHERE IMPED_NOM_LOGIQUE = @i AND IMPED_ONLY_AMITEL = 1", ct,
                                                      new SqlParameter("@i", imprimante));
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0) return IssueGeste.Refuser(MessagesImpression.ImprimanteAmitel);
        }

        // La cloture de « Éditions différées », jouee par son ecrivain dans la transaction de ce geste (meme imprimante, memes refus).
        var valeurs = new Dictionary<string, string>();
        if (saisie.Length > 0) valeurs[EcrivainEditionsDifferees.ChampImprimante] = saisie;
        var cloture = await new EcrivainEditionsDifferees().JouerAsync(
            geste.Pour(new GesteEcran(TypeGeste.Agir, [groupe], valeurs) { Nom = EcrivainEditionsDifferees.Cloturer }), ct);
        if (cloture is not IssueGeste.Fait cloturee) return cloture;

        var envoi = await ImprimeurGroupes.ImprimerAsync(geste, codeGreffe, groupe, tout: false, contexte, ct);
        return Issue($"File {lot} imprimée en une fois", $"File {lot} clôturée", cloturee.Traces, groupe, envoi, contexte.Imprimante.Nature);
    }

    /// <summary>Ce que le geste dit d'un envoi : sorti (<paramref name="reussi"/>) ou retenu, ou en erreur avec son motif (<paramref name="echoue"/> :
    /// ecrit, en avertissement).</summary>
    internal static IssueGeste Issue(string reussi, string echoue, IEnumerable<TraceGeste> tracesAvant, string groupe, ImprimeurGroupes.Envoi envoi,
                                     string nature)
    {
        var message = !envoi.Imprime
            ? $"{echoue} : l'impression a échoué, le groupe est en erreur. {envoi.Motif} Relancez-le depuis « Lots » une fois la cause corrigée."
            : envoi.Retenue
                ? $"{reussi} : {Documents(envoi)} retenus sur « {envoi.Physique} » (PaperCut) ; libérez-les devant l'imprimante, dans « En attente »."
                : $"{reussi} : {Documents(envoi)} sur « {envoi.Logique} » ({envoi.Physique}, {nature}).";
        return new IssueGeste.Fait(message, [.. tracesAvant, .. envoi.Traces], [groupe])
        {
            Avertissement = !envoi.Imprime,
            Editions = [.. envoi.Editions],
        };
    }

    private static string Documents(ImprimeurGroupes.Envoi e)
        => $"{e.Documents} document{(e.Documents > 1 ? "s" : "")}, {e.Pages} page{(e.Pages > 1 ? "s" : "")}";
}

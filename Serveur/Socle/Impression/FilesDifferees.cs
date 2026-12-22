using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Impression;

/// <summary>
/// SED-004 -- ACCUMULER DES DOCUMENTS DANS UNE FILE ET L'IMPRIMER EN UNE FOIS (lot 13 du plan-78e3a1ea). Une « file » est un lot differe de RIG v2
/// (v2.LOT, LOT_DIRECT = 0) et son groupe d'impression OUVERT (v2.GROUPE_IMPRESSION, GPIMP_DATE_FIN NULL) : les editions a imprimer y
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
                lots.Add((Texte(r, "GPIMP_NUM_GROUPE"), Texte(r, "LOT_NOM"), Texte(r, "GPIMP_NOM_IMPRIMANTE"),
                          r["GPIMP_DATE_DEBUT"] is DateTime d ? d : null, Convert.ToInt32(r["NB"], CultureInfo.InvariantCulture),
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
                var id = Convert.ToInt32(r["DMNED_ID_DMNED"], CultureInfo.InvariantCulture);
                var libelle = Texte(r, "DMNED_LIBELLE_DOCUMENT");
                int? exemplaires = r["DMNED_NOMBRE_EXEMPLAIRE"] is DBNull ? null : Convert.ToInt32(r["DMNED_NOMBRE_EXEMPLAIRE"], CultureInfo.InvariantCulture);
                var groupe = Texte(r, "GPIMP_NUM_GROUPE");
                if (!detail.TryGetValue(groupe, out var liste)) detail[groupe] = liste = [];
                liste.Add(new DocumentEnFile(id, libelle.Length > 0 ? libelle : $"Document {id}", Texte(r, "DMNED_DESIGNATION_DESTINATAIRE"), exemplaires,
                                             r["DMNED_IMPRESSION"] is not bool b || b, produits.Contains(id), Texte(r, "DMNED_PHASE_TRAITEMENT")));
            }
        }
        foreach (var l in lots)
            files.Add(new FileImpression(l.Groupe, l.Lot, l.Imprimante, l.Debut, l.Documents, l.Barres, [.. detail.GetValueOrDefault(l.Groupe) ?? []]));
        return new FilesImpression([.. files], [.. await ListeAsync(cn, "SELECT LOT_NOM FROM v2.LOT WHERE LOT_ACTIF = 1 AND NOT LOT_DIRECT = 1 ORDER BY LOT_NOM", ct)],
                                   [.. await ListeAsync(cn, "SELECT IMPED_NOM_LOGIQUE FROM v2.IMPRIMANTE_EDITION ORDER BY IMPED_NOM_LOGIQUE", ct)]);
    }

    /// <summary>Les editions des files ouvertes qui ont deja leur document.</summary>
    private static async Task<HashSet<int>> ProduitsAsync(SqlConnection cn, CancellationToken ct)
    {
        var ids = new HashSet<int>();
        await using var cmd = new SqlCommand("""
            SELECT e.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS e JOIN v2.GROUPE_IMPRESSION AS g ON g.GPIMP_NUM_GROUPE = e.DMNED_NUM_GROUPE
            WHERE g.GPIMP_DATE_FIN IS NULL AND e.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL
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
            SELECT TOP (1) LOT_NOM, CONVERT(bit, ISNULL(LOT_DIRECT, 0)), CONVERT(bit, ISNULL(LOT_ACTIF, 0)), ISNULL(LOT_NOM_IMPRIMANTE, '')
            FROM v2.LOT WHERE LOT_NOM = @l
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
                SELECT ISNULL(e.DMNED_LIBELLE_DOCUMENT, ''), ISNULL(e.DMNED_PHASE_TRAITEMENT, ''), ISNULL(e.DMNED_NUM_GROUPE, ''),
                       ISNULL(g.GPIMP_NOM_LOT, ''), ISNULL(e.DMNED_IMPRIMANTE, '')
                FROM v2.DEMANDE_EDITION AS e WITH (UPDLOCK, ROWLOCK) LEFT JOIN v2.GROUPE_IMPRESSION AS g ON g.GPIMP_NUM_GROUPE = e.DMNED_NUM_GROUPE
                WHERE e.DMNED_ID_DMNED = @id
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
                UPDATE v2.DEMANDE_EDITION SET DMNED_LOT = @l, DMNED_IMPRESSION = 1, DMNED_NUM_GROUPE = @g, DMNED_NUM_ORDRE_GROUPE = NULL
                WHERE DMNED_ID_DMNED = @id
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
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) GPIMP_NUM_GROUPE FROM v2.GROUPE_IMPRESSION WITH (UPDLOCK, HOLDLOCK)
            WHERE GPIMP_PHASE_TRAITEMENT = 'I' AND GPIMP_NOM_LOT = UPPER(@l) AND GPIMP_DATE_FIN IS NULL ORDER BY GPIMP_DATE_DEBUT DESC
            """, ct, new SqlParameter("@l", lot)))
            if (await r.ReadAsync(ct)) return (r.GetString(0).Trim(), false);
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        await geste.EcrireAsync("""
            INSERT INTO v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE, GPIMP_NOM_LOT, GPIMP_DATE_DEBUT, GPIMP_DATE_FIN, GPIMP_NOM_IMPRIMANTE, GPIMP_PHASE_TRAITEMENT)
            VALUES (@g, @l, @d, NULL, @i, 'I')
            """, ct, new SqlParameter("@g", numero), new SqlParameter("@l", lot.ToUpperInvariant()), new SqlParameter("@d", geste.Maintenant),
            new SqlParameter("@i", imprimante.Length == 0 ? DBNull.Value : imprimante));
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
            SELECT ISNULL(GPIMP_NOM_LOT, ''), ISNULL(GPIMP_NOM_IMPRIMANTE, '') FROM v2.GROUPE_IMPRESSION WHERE GPIMP_NUM_GROUPE = @g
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

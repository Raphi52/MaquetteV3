using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.ModeleRcs;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

public static partial class LectureInformationsDossier
{
    // Ne jamais découper une clé du navigateur pour en faire un identifiant SQL. Le lecteur connaît
    // les vraies tables, leurs clés et les lignes du dossier. Le catalogue métier limite les colonnes.
    internal sealed class SourceCorrection
    {
        private sealed record Colonne(string Table, string Id, string Nom, DbColumn Type, string Champ, bool Requis);
        private readonly Dictionary<string, List<Colonne>> tables = [];
        private readonly Dictionary<string, (Colonne Colonne, Ligne Ligne)> champs = [];
        private Dictionary<string, TableDeReference> references = [];
        public string Processus { get; private set; } = "";
        public string Version { get; private set; } = "";
        public string[] Cles => [.. champs.Keys];

        internal void Initialiser(string type, Dictionary<string, TableDeReference> refs)
        {
            references = refs;
            Processus = type.FirstOrDefault() switch { 'A' => "XACORRI", 'B' => "XBCORRI", _ => "" };
        }

        /// <param name="cible">La table du modèle neuf qui porte ces lignes (« rcs.Exercice »), et <paramref name="noms"/> le nom neuf de chaque colonne ; null : v2.<paramref name="table"/>.</param>
        internal void Decrire(string table, string id, IEnumerable<DbColumn> colonnes, string? cible = null, Dictionary<string, string>? noms = null)
        {
            var liste = tables[table] = [];
            var modele = InformationsDossier.Sections.Single(s => s.Table == table);
            foreach (var col in colonnes)
            {
                var champ = SansPrefixe(col.ColumnName);
                // Une adresse est un lien, le SIREN et la nature du registre engagent d'autres fiches.
                // Leur modification ne se réduit pas à remplacer la valeur affichée.
                if (champ.StartsWith("ID_", StringComparison.Ordinal) || champ is "TYPE_RCS" or "NUM_ORDRE" or "SUPPRIME" or "SUPPRIM_DATE_FIN"
                    or "DATE_MAJ_INFOG" or "DATE_MAJ_INTERG"
                    || ChampsRequisDossier.Systeme.Contains((table, champ)) || !modele.Champs.Any(c => c.Colonne == champ)) continue;
                // En l'absence du référentiel, le libellé de l'écran n'est pas un code à enregistrer.
                if (champ.Contains("SIREN", StringComparison.Ordinal) || !references.ContainsKey(Textes.Suffixe().Replace(champ, ""))
                    && (champ.StartsWith("CODE_", StringComparison.Ordinal) || champ is "FONCTION_DIRIGEANT" or "CIVILITE" or "FORME_JURIDIQUE_UTI" or "MOTIF_IMMAT")) continue;
                var nom = noms is null ? col.ColumnName : noms.GetValueOrDefault(col.ColumnName);
                if (nom is null || col.DataTypeName is not ("varchar" or "nvarchar" or "char" or "nchar" or "text" or "ntext"
                    or "datetime" or "date" or "datetime2" or "smalldatetime" or "bit" or "int" or "smallint" or "tinyint"
                    or "decimal" or "money" or "numeric" or "float" or "real")) continue;
                liste.Add(new(cible ?? $"v2.[{table}]", id, nom, col, champ,
                    col.AllowDBNull == false || ChampsRequisDossier.EstRequis(table, champ)));
            }
        }

        internal void Retenir(Bloc[] blocs, Func<Bloc, Ligne, string> fin)
        {
            // Les valeurs brutes incluent les liens, les suppressions et les dates, même si deux codes ont le même libellé.
            Version = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                blocs.Select(b => new { b.Table, Lignes = b.Lignes.OrderBy(l => l.Id) }))));
            if (Processus.Length == 0) return;
            foreach (var b in blocs)
            {
                if (!tables.TryGetValue(b.Table, out var colonnes)) continue;
                var permis = InformationsDossier.Sections.Single(s => s.Table == b.Table).Champs
                    .Where(c => c.Processus.Split(' ').Contains(Processus)).Select(c => c.Colonne).ToHashSet();
                foreach (var l in b.Lignes.Where(l => fin(b, l).Length == 0))
                    foreach (var c in colonnes.Where(c => permis.Contains(c.Champ)))
                        champs.Add($"{b.Table}[{l.Id}].{c.Champ}", (c, l));
            }
        }

        private static string Citer(string nom) => "[" + nom.Replace("]", "]]", StringComparison.Ordinal) + "]";

        private async Task<object?> ConvertirAsync(Colonne c, string texte, SqlConnection cn, SqlTransaction tx, CancellationToken ct)
        {
            if (texte.Length == 0) return c.Requis ? null : DBNull.Value;
            if (texte != texte.Trim() || texte.Any(x => char.IsControl(x) && x is not ('\n' or '\r' or '\t'))) return null;
            var type = c.Type.DataTypeName;
            if (type == "bit") return texte switch { "Oui" => true, "Non" => false, _ => null };
            if (type is "date" or "datetime" or "datetime2" or "smalldatetime")
                return DateTime.TryParseExact(texte, "dd/MM/yyyy", Francais, DateTimeStyles.None, out var date)
                    && date.Year >= 1753 && (type != "smalldatetime" || date.Year is >= 1900 and < 2079) ? date : null;
            if (type is "smallint" or "tinyint" or "int")
                return int.TryParse(texte, NumberStyles.None, Francais, out var n) &&
                    n <= (type == "tinyint" ? byte.MaxValue : type == "smallint" ? short.MaxValue : int.MaxValue) ? n : null;
            if (type is "decimal" or "numeric" or "money" or "float" or "real")
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(texte, @"^(?:[0-9]+|[0-9]{1,3}(?:[ \u00a0\u202f][0-9]{3})+)(?:,[0-9]+)?$") ||
                    !decimal.TryParse(texte.Replace("\u202f", "").Replace("\u00a0", "").Replace(" ", ""),
                    NumberStyles.AllowDecimalPoint, Francais, out var montant)) return null;
                // Un pourcentage : un flottant de RIG v2, un decimal(9, 4) du modèle cible (les parts d'un bénéficiaire) ; un montant est un decimal(19, 4).
                if (type is "float" or "real" || c.Type.NumericPrecision == 9) return montant <= 100 && decimal.Round(montant, 4) == montant ? montant : null;
                if (type == "money" && montant > 922337203685477.5807m) return null;
                if (c.Type.NumericPrecision is int precision && c.Type.NumericScale is int scale &&
                    montant >= 1 && decimal.Truncate(montant).ToString(CultureInfo.InvariantCulture).Length > precision - scale) return null;
                return decimal.Round(montant, Math.Min(c.Type.NumericScale ?? 2, 2)) == montant ? montant : null;
            }
            if (references.TryGetValue(Textes.Suffixe().Replace(c.Champ, ""), out var reference))
            {
                // Accepter un code existant ou un libellé sans ambiguïté. Jamais un libellé écrit à la place du code.
                var code = Citer(reference.Valeur);
                await using var q = new SqlCommand($"SELECT DISTINCT TOP (2) {code} FROM {reference.Source} AS x WHERE {code}=@v OR {Citer(reference.Libelle)}=@v", cn, tx);
                q.Parameters.AddWithValue("@v", texte);
                await using var r = await q.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct)) return null;
                texte = r.GetString(0).Trim();
                if (await r.ReadAsync(ct)) return null;
            }
            else if (c.Champ is "CLOTURE_STATUTAIRE" or "DATE_CLOTURE")
            {
                if (!DateTime.TryParseExact(texte + "/2000", "dd/MM/yyyy", Francais, DateTimeStyles.None, out var jour)) return null;
                texte = jour.ToString("ddMM", CultureInfo.InvariantCulture);
            }
            if (texte.Length > c.Type.ColumnSize) return null;
            // Une colonne non Unicode ne doit ni tronquer ni remplacer silencieusement les caractères.
            if (type is "varchar" or "char" or "text")
            {
                await using var q = new SqlCommand("""
                    SELECT CASE WHEN CONVERT(nvarchar(max),CONVERT(varchar(max),@texte)) COLLATE Latin1_General_100_BIN2 = @texte
                        AND DATALENGTH(CONVERT(varchar(max),@texte)) <= @taille THEN 1 ELSE 0 END
                    """, cn, tx);
                q.Parameters.AddWithValue("@texte", texte);
                q.Parameters.AddWithValue("@taille", c.Type.ColumnSize!.Value);
                if (await q.ExecuteScalarAsync(ct) is not 1) return null;
            }
            return texte;
        }

        // Deux libellés, deux écritures d’un nombre ou un code et son libellé peuvent désigner la même valeur.
        private static bool MemeValeur(object? brute, object valeur) => valeur switch
        {
            DBNull => brute is null,
            string texte => brute is string lu && lu.TrimEnd() == texte,
            int or decimal => brute is not null && Convert.ToDecimal(brute, Francais) == Convert.ToDecimal(valeur, Francais),
            _ => Equals(brute, valeur)
        };

        // Comparer les valeurs brutes de la relecture aux valeurs converties avant l'écriture.
        // Un libellé, un arrondi d'affichage ou un UPDATE réussi ne confirme pas la valeur enregistrée.
        internal void VerifierRelecture(Dictionary<string, object> attendues)
        {
            foreach (var (cle, valeur) in attendues)
                if (!champs.TryGetValue(cle, out var lu) || !MemeValeur(lu.Ligne.Colonnes[lu.Colonne.Champ], valeur))
                    throw new RefusCorrection($"La relecture ne confirme pas la modification de {cle}.", 409);
        }

        internal async Task<Dictionary<string, object>> ControlerAsync(InformationsDossierLues fiche, CorrectionDossier[] corrections,
                                                                       SqlConnection cn, SqlTransaction tx, bool appliquer, CancellationToken ct)
        {
            var valeurs = fiche.Blocs.SelectMany(b => b.Lignes.SelectMany(l => l.Valeurs.Select(p => ($"{b.Table}[{l.Id}].{p.Key}", p.Value))))
                .ToDictionary(p => p.Item1, p => p.Value);
            var vues = new Dictionary<string, object>();
            var nommes = new Dictionary<(string Vue, int Ligne), Dictionary<string, object?>>();
            foreach (var x in corrections)
            {
                if (x?.Cle is null || x.Apres is null || vues.ContainsKey(x.Cle) || !champs.TryGetValue(x.Cle, out var cible) || x.Apres == x.Avant)
                    throw new RefusCorrection("Champ absent, protégé, répété ou inchangé.");
                if (valeurs[x.Cle] != x.Avant) throw new RefusCorrection("La valeur d’origine a changé. Relisez le dossier.", 409);
                var (c, ligne) = cible;
                var valeur = await ConvertirAsync(c, x.Apres, cn, tx, ct) ?? throw new RefusCorrection($"Valeur incorrecte pour {x.Cle}.");
                if (MemeValeur(ligne.Colonnes[c.Champ], valeur)) throw new RefusCorrection($"Valeur inchangée pour {x.Cle}.");
                vues.Add(x.Cle, valeur);
                if (!appliquer) continue;
                // Un nom ou un état civil est une identité, qui ne se modifie pas : ses corrections en ajoutent une, toutes ensemble.
                if (PersonnesRcs.SurIdentite(c.Table, c.Nom))
                {
                    if (!nommes.TryGetValue((c.Table, ligne.Id), out var changements)) nommes[(c.Table, ligne.Id)] = changements = [];
                    changements[c.Nom] = valeur is DBNull ? null : valeur;
                    continue;
                }
                await using var cmd = new SqlCommand($"UPDATE {PersonnesRcs.TableDe(c.Table)} SET {Citer(c.Nom)}=@valeur WHERE {PersonnesRcs.CleDe(c.Table) ?? Citer(c.Id)}=@id", cn, tx);
                cmd.Parameters.AddWithValue("@valeur", valeur);
                cmd.Parameters.AddWithValue("@id", ligne.Id);
                try
                {
                    if (await cmd.ExecuteNonQueryAsync(ct) != 1) throw new RefusCorrection("La ligne a changé.", 409);
                }
                // Une contrainte de la base refuse la valeur (un lieu de liquidation hors de sa liste) : c'est l'agent qui corrige, pas une erreur du serveur.
                catch (SqlException e) when (e.Number == 547) { throw new RefusCorrection($"Valeur incorrecte pour {x.Cle}."); }
            }
            foreach (var ((vue, ligne), changements) in nommes)
                try { await PersonnesRcs.CorrigerRoleAsync(cn, tx, vue, ligne, changements, DateTime.Today, ct); }
                catch (SqlException e) when (e.Number == 547) { throw new RefusCorrection("Un nom est nécessaire : une personne ne peut pas rester sans nom ni dénomination."); }
            if (appliquer)
            {
                // Comme EcrivainModificationRcs, dater le dossier uniquement au moment de la décision.
                await using var date = new SqlCommand("UPDATE rcs.Dossier SET ModifieLe=SYSDATETIME() WHERE Id=@id", cn, tx);
                date.Parameters.AddWithValue("@id", fiche.Id);
                if (await date.ExecuteNonQueryAsync(ct) != 1) throw new RefusCorrection("Le dossier a changé.", 409);
            }
            return vues;
        }
    }
}

internal sealed class RefusCorrection(string message, int statut = 422) : Exception(message)
{
    internal int Statut => statut;
}

/// <summary>La validation hiérarchique de la fiche du greffe. Les droits de consultation VDOSSIER/VGED sont
/// ceux de PROC_VDOSSIER (tests/SoclePreferencesCheck/preferences_v2_rig_dev.sql). Le droit de corriger est
/// celui du processus de correction de la fiche, et ne donne jamais le droit de valider sa propre demande.</summary>
internal static class EcritureInformationsDossier
{
    private sealed record Depot(int Id, string Version, int Auteur, int Destinataire, string De, string Pour,
                                CorrectionDossier[] Corrections, bool? Accord, int? Responsable);

    // SOC-001 et SOC-002 : compte admis, actif, rattaché à ce greffe, droits réels et non le nom du rôle. Le code 9999 n'est pas un autre
    // greffe : c'est celui d'un compte créé par Amitel (ServiceComptes.CodeGreffeAmitel), et celui de tous les services repris de RIG_DEV.
    // Sans lui, personne ne lisait la fiche sur la copie de RIG_DEV (conv-3046). Un compte d'un autre greffe reste refusé.
    private const string Agents = $"""
        SELECT c.Id, correction.Fonction, c.CompteWindows
        FROM soc.Compte c JOIN soc.Service s ON s.Id=c.IdService
        LEFT JOIN soc.Droit correction ON correction.IdCompte=c.Id AND correction.Fonction IN ('XACORRI','XBCORRI')
        WHERE c.Desactive=0 AND c.CodeGreffe IN (@g,'{ServiceComptes.CodeGreffeAmitel}') AND s.CodeGreffe IN (@g,'{ServiceComptes.CodeGreffeAmitel}')
          AND LTRIM(RTRIM(c.CompteWindows))<>''
          AND EXISTS (SELECT 1 FROM soc.CompteRole r WHERE r.IdCompte=c.Id)
          AND EXISTS (SELECT 1 FROM soc.Droit d WHERE d.IdCompte=c.Id AND d.Fonction IN ('VDOSSIER','VGED'))
        """;

    // Même choix pour la tâche, la fiche et la décision sous verrou. Le titulaire garde la priorité.
    // À défaut, même ordre qu'au dépôt. Sans candidat la demande reste ouverte, sans écriture à la lecture.
    internal const string Attribution = $"""
        OUTER APPLY (
            SELECT TOP (1) h.Id, h.CompteWindows FROM ({Agents}) h
            WHERE m.Accord IS NULL AND h.Id<>m.Auteur AND h.Fonction=m.Processus
            ORDER BY CASE WHEN h.Id=m.Destinataire THEN 0 ELSE 1 END, h.Id
        ) responsable
        """;

    private static async Task<Depot?> DerniereAsync(SqlConnection cn, SqlTransaction? tx, string greffe, int dossier, CancellationToken ct)
    {
        await using var q = new SqlCommand($"""
            SELECT TOP (1) m.Id,m.VersionLue,m.Auteur,m.Destinataire,a.CompteWindows,
                COALESCE(responsable.CompteWindows,d.CompteWindows),m.Corrections,m.Accord,responsable.Id
            FROM soc.ModificationDossier m
            JOIN soc.Compte a ON a.Id=m.Auteur JOIN soc.Compte d ON d.Id=m.Destinataire
            {Attribution}
            WHERE m.Dossier=@id ORDER BY m.Id DESC
            """, cn, tx);
        q.Parameters.AddWithValue("@g", greffe);
        q.Parameters.AddWithValue("@id", dossier);
        await using var r = await q.ExecuteReaderAsync(ct);
        return !await r.ReadAsync(ct) ? null : new(r.GetInt32(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3),
            r.GetString(4), r.GetString(5), JsonSerializer.Deserialize<CorrectionDossier[]>(r.GetString(6))!,
            r.IsDBNull(7) ? null : r.GetBoolean(7), r.IsDBNull(8) ? null : r.GetInt32(8));
    }

    private static async Task<Dictionary<int, HashSet<string>>> DroitsAsync(SqlConnection cn, SqlTransaction? tx, string greffe, Appelant agent, CancellationToken ct)
    {
        await using var q = new SqlCommand(Agents, cn, tx);
        q.Parameters.AddWithValue("@g", greffe);
        var agents = new Dictionary<int, HashSet<string>>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var id = r.GetInt32(0);
            if (!agents.TryGetValue(id, out var droits)) agents.Add(id, droits = new(StringComparer.OrdinalIgnoreCase));
            if (!r.IsDBNull(1)) droits.Add(r.GetString(1).Trim());
        }
        // Un compte sans consultation ne doit pas apprendre si le numéro ou la clé demandée existe.
        if (!agents.ContainsKey(agent.Id)) throw new RefusCorrection("Accès au dossier refusé.", 403);
        return agents;
    }

    private static async Task<bool> VerrouilleAsync(SqlConnection cn, SqlTransaction? tx, int dossier, CancellationToken ct)
    {
        // Même règle d'état que VerrouDemandeV2, sur les demandes rattachées au dossier RCS.
        await using var q = new SqlCommand("""
            SELECT TOP (1) 1 FROM v2.DEMANDE WHERE DMND_ID_DSRCS=@id
              AND (DMND_EN_COURS=1 OR DMND_ETAT_DEMANDE IN ('W','I','N'))
            """, cn, tx);
        q.Parameters.AddWithValue("@id", dossier);
        return await q.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<InformationsDossierDemande> LireAsync(SqlConnection cn, string greffe, string numero, Appelant agent, CancellationToken ct,
                                                                  SqlTransaction? tx = null, Dictionary<string, object>? attendues = null)
    {
        var agents = await DroitsAsync(cn, tx, greffe, agent, ct);
        var source = new LectureInformationsDossier.SourceCorrection();
        var fiche = await LectureInformationsDossier.LireAsync(cn, numero, tx, source, ct);
        if (fiche is null) return new(null);
        if (attendues is not null) source.VerifierRelecture(attendues);
        var habilite = agents[agent.Id].Contains(source.Processus);
        var depot = await DerniereAsync(cn, tx, greffe, fiche.Id, ct);
        if (depot is { Accord: null })
        {
            var decide = agent.Id == depot.Responsable && habilite;
            var visible = decide || agent.Id == depot.Auteur;
            return new(fiche, new(source.Version, [], visible ? new(depot.Id, depot.De, depot.Pour, depot.Corrections, decide) : null,
                !visible ? "Une demande est déjà en cours." : depot.Responsable is null
                    ? "Le destinataire n’est plus habilité. La demande reste en attente d’un responsable du greffe." : ""));
        }
        var refus = source.Cles.Length == 0 ? "Aucun champ de correction sur ce dossier."
            : !agents.Any(a => a.Key != agent.Id && a.Value.Contains(source.Processus)) ? "Aucun autre responsable habilité dans ce greffe."
            : await VerrouilleAsync(cn, tx, fiche.Id, ct) ? "Le dossier est verrouillé par une demande en cours." : "";
        var decision = depot is not null && (depot.Auteur == agent.Id || depot.Destinataire == agent.Id)
            ? $"Demande n° {depot.Id} {(depot.Accord == true ? "validée" : "refusée")} par {depot.Pour}. " : "";
        return new(fiche, new(source.Version, refus.Length == 0 ? source.Cles : [], null, decision + refus));
    }

    public static async Task<InformationsDossierDemande> JouerAsync(SqlConnection cn, string greffe, string numero, Appelant agent, GesteDossier geste, CancellationToken ct)
    {
        if (geste.Corrections is null || geste.Demande.HasValue != geste.Accord.HasValue ||
            (geste.Demande is null) == (geste.Corrections.Length == 0)) throw new RefusCorrection("Demande vide ou décision incohérente.");
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var agents = await DroitsAsync(cn, tx, greffe, agent, ct);
        await using (var verrou = new SqlCommand("SELECT Id FROM rcs.Dossier WITH (UPDLOCK) WHERE Id=@id", cn, tx))
        {
            verrou.Parameters.AddWithValue("@id", geste.Dossier);
            if (await verrou.ExecuteScalarAsync(ct) is null) throw new RefusCorrection("Dossier introuvable.", 404);
        }
        var source = new LectureInformationsDossier.SourceCorrection();
        var fiche = await LectureInformationsDossier.LireAsync(cn, numero, tx, source, ct);
        if (fiche?.Id != geste.Dossier) throw new RefusCorrection("Dossier différent ou absent.", 409);
        var habilite = agents[agent.Id].Contains(source.Processus);
        var depot = await DerniereAsync(cn, tx, greffe, fiche.Id, ct);
        if (geste.Demande is not null)
        {
            if (depot is not { Accord: null } || depot.Id != geste.Demande) throw new RefusCorrection("Cette demande n’est plus en attente.", 409);
            if (!habilite || depot.Responsable != agent.Id || depot.Auteur == agent.Id)
                throw new RefusCorrection("Seul le responsable destinataire habilité peut décider.", 403);
        }
        else if (depot is { Accord: null }) throw new RefusCorrection("Une demande est déjà en attente.", 409);

        var corrections = geste.Demande is null ? geste.Corrections : depot!.Corrections;
        Dictionary<string, object>? valeurs = null;
        if (geste.Accord != false)
        {
            if (geste.Accord == true && !agents.ContainsKey(depot!.Auteur))
                throw new RefusCorrection("L’auteur n’est plus habilité à demander cette modification.", 403);
            if (geste.Version != source.Version || (geste.Accord == true && depot!.Version != source.Version))
                throw new RefusCorrection("Le dossier a changé depuis la saisie. Relisez-le avant de proposer une nouvelle correction.", 409);
            if (await VerrouilleAsync(cn, tx, fiche.Id, ct)) throw new RefusCorrection("Le dossier est verrouillé par une demande en cours.", 409);
            valeurs = await source.ControlerAsync(fiche, corrections, cn, tx, geste.Accord == true, ct);
        }
        if (geste.Demande is null)
        {
            var pour = agents.Where(x => x.Value.Contains(source.Processus) && x.Key != agent.Id).Select(x => (int?)x.Key).Min()
                ?? throw new RefusCorrection("Aucun autre responsable habilité dans ce greffe.");
            await using var q = new SqlCommand("""
                INSERT INTO soc.ModificationDossier(Dossier,Numero,Processus,VersionLue,Auteur,Destinataire,Corrections)
                VALUES (@id,@n,@p,@v,@a,@d,@c)
                """, cn, tx);
            q.Parameters.AddWithValue("@id", fiche.Id);
            q.Parameters.AddWithValue("@n", fiche.Numero);
            q.Parameters.AddWithValue("@p", source.Processus);
            q.Parameters.AddWithValue("@v", source.Version);
            q.Parameters.AddWithValue("@a", agent.Id);
            q.Parameters.AddWithValue("@d", pour);
            q.Parameters.AddWithValue("@c", JsonSerializer.Serialize(corrections));
            await q.ExecuteNonQueryAsync(ct);
        }
        else
        {
            await using var q = new SqlCommand("""
                UPDATE soc.ModificationDossier SET Destinataire=@responsable,Accord=@oui,DecideeLe=SYSDATETIME()
                WHERE Id=@id AND Accord IS NULL
                """, cn, tx);
            q.Parameters.AddWithValue("@responsable", agent.Id);
            q.Parameters.AddWithValue("@id", depot!.Id);
            q.Parameters.AddWithValue("@oui", geste.Accord!.Value);
            if (await q.ExecuteNonQueryAsync(ct) != 1) throw new RefusCorrection("Demande déjà traitée.", 409);
        }
        var apres = await LireAsync(cn, greffe, numero, agent, ct, tx, geste.Accord == true ? valeurs : null);
        if (apres.Informations?.Id != fiche.Id || (geste.Demande is null) != (apres.Circuit?.Attente is not null))
            throw new RefusCorrection("La relecture n’a pas confirmé le geste.", 409);
        await JournalGestes.EcrireAsync(cn, tx, agent, "PROC_VDOSSIER", "dossier", $"Modification du dossier {fiche.Numero}",
            fiche.Id.ToString(CultureInfo.InvariantCulture), geste.Accord switch { null => "a cree", true => "a valide", false => "a modifie" },
            geste.Demande is not null && depot!.Destinataire != agent.Id ? new { depot.Destinataire } : null,
            new { Demande = geste.Demande ?? apres.Circuit!.Attente!.Id, geste.Accord, Corrections = corrections }, ct);
        await tx.CommitAsync(ct);
        return apres;
    }
}

using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La SUITE DE LA PC et l'HISTORIQUE D'ÉTAT de l'étape « Procédure collective » de PROC_MPC (lot 30 du plan-0b5d53ce, 08/12/2026), et la
/// consolidation de l'historique d'état que RIG v2 refait à CHAQUE sauvegarde d'une PC.
///
/// SOURCE (ancien RIG) :
///   - « Suite de la PC » (OPE_HISTO_PC.cs, deux fois dans OPE_PROCEDURE_COLLECTIVE.Designer.cs:67-68 et :529-547 ; OPE_PREVENTION.Designer.cs:41-42) :
///     code et date de solution, code et date de clôture (OperationSuitePC, ModeHistorique = false : PRCLL_CODE_SOLUTION, _DATE_SOLUTION, _CODE_CLOTURE,
///     _DATE_CLOTURE, OPE_HISTO_PC.cs:92-96), et les mêmes « origine » (OperationHistoriquePC, ModeHistorique = true : les colonnes _2, :97-101 ; titres
///     suffixés « origine », :61-77). Prévention : PREVE_CODE_SOLUTION, _DATE_SOLUTION, _CODE_CLOTURE, _DATE_CLOTURE, et « origine » la seule solution
///     (_2 ; sa clôture origine est masquée, :111-114). Les codes : CODE_SOLUTION et CODE_CLOTURE du type « PC » ou « PR » (ULT_COMBO_CODE_SOLUTION.cs:35-46,
///     ULT_COMBO_CODE_CLOTURE.cs:33-46 ; Outils.makeSqlStandard : une valeur non UTILISABLE_SAISIE ne se choisit plus). La solution d'une PC ne s'affiche
///     que sur une PC ouverte (sauvegarde, ouverture, rétablissement ou sortie de crise : RefreshVisibleAndAffichage :122-131). RIG v2 ne bloque sur aucune
///     de ces saisies : les contrôles de DoVerifier sur la solution sont des avertissements (OPE_PROCEDURE_COLLECTIVE.cs:905-920, FrmRapportVerification.cs:117).
///     Effets (OPE_PROCEDURE_COLLECTIVE.cs:139-157) : le code de solution, le code de solution origine, le code de clôture, la date de solution et la date de
///     solution origine relancent le forfait (ForRefreshForfait :667-670) ; la date de solution change la fonction des juges (MAJJuges_JCouJCT :663-665,
///     :681-691) ; tous entrent dans l'état et le type recalculés par ProcedureCollective.Sauve (recupEtatPC, recupTypePC).
///   - « Historique » (OPE_ETAT_HISTO_PC.cs:85-130) : un état ajouté (date et état obligatoires : « La date est obligatoire », « L'état de la PC est
///     obligatoire » ; liste PC_ETAT des états « à sauver », EtatsSauvables, ULT_COMBO_PC_ETAT.cs:109-114), un état supprimé (la ligne choisie,
///     RemoveHisto :113-124). Le tableau est trié par date décroissante (InitZoneSaisie :155) : le n° d'un état est son rang dans ce tableau.
///   - LA CONSOLIDATION (ProcedureCollective.Sauve, Outils\DLL\RigMetier\JUDICIAIRE\ProcedureCollective.cs:3038-3053, MajListPcEtatHisto :4075-4530) :
///     à chaque sauvegarde d'une PC non extérieure, les états que ses codes et ses dates impliquent sont ajoutés à PC_ETAT_HISTO s'ils manquent (même
///     code, non supprimé), sinon leur date est recopiée. Repris règle par règle ci-dessous (Consolider), avec deux traits de RIG v2 gardés tels quels :
///     une date de décision vide vaut le 01/01/1800 de DBDateTime.ValeurNull dans les comparaisons (jamais dans la loi LJSO), et l'état s'écrit alors
///     sans date (RIG v2 l'écrit et envoie un courriel à la hotline, _EnvoiMailErreurSaisie, que la V3 n'envoie pas) ; « PRCLL_DATE_CLOTURE.Valeur != null »
///     et « PRCLL_DATE_SOLUTION.Valeur != null » sont toujours vrais (un DateTime) : CLORP, EPTSC, CTSCA, RPTSC prennent la date de clôture, PLSAU et PLTSC
///     la date de solution, même quand leur code est dans la colonne origine.
/// Tout est contrôlé AVANT toute écriture : un refus met son champ en rouge et n'écrit rien.
/// </summary>
internal static class SuitePcV2
{
    /// <summary>La section de la fiche et ses champs (titres de RIG v2, OPE_HISTO_PC.Designer.cs:72-100, « origine » ajouté en mode historique).</summary>
    internal const string Section = "Suite de la PC";
    internal const string ChampCodeSolution = "Code de la solution", ChampDateSolution = "Date de la solution", ChampCodeCloture = "Code de la clôture",
                          ChampDateCloture = "Date de la clôture", ChampCodeSolution2 = "Code de la solution origine", ChampDateSolution2 = "Date de la solution origine",
                          ChampCodeCloture2 = "Code de la clôture origine", ChampDateCloture2 = "Date de la clôture origine";

    /// <summary>La section « Historique d'état » (OPE_ETAT_HISTO_PC, titre « Historique », OPE_PROCEDURE_COLLECTIVE.Designer.cs:489).</summary>
    internal const string SectionHisto = "Historique d'état";
    internal const string ChampHisto = "Historique des états", ChampEtatAjoute = "État à ajouter", ChampDateEtat = "Date de l'état",
                          ChampNumEtat = "N° de l'état à supprimer";

    private static readonly string[] ChampsSuite =
        [ChampCodeSolution, ChampDateSolution, ChampCodeCloture, ChampDateCloture, ChampCodeSolution2, ChampDateSolution2, ChampCodeCloture2, ChampDateCloture2];

    /// <summary>Les saisies lues ici, comme clés « Section › Libellé ».</summary>
    internal static readonly string[] Saisies =
    [
        .. ChampsSuite.Select(c => GesteEcran.Cle(Section, c)),
        GesteEcran.Cle(SectionHisto, ChampEtatAjoute), GesteEcran.Cle(SectionHisto, ChampDateEtat), GesteEcran.Cle(SectionHisto, ChampNumEtat),
    ];

    /// <summary>La suite lue ou prévue. Une prévention n'a pas de clôture origine.</summary>
    internal sealed record Suite(string? CodeSolution, DateTime? Solution, string? CodeCloture, DateTime? Cloture,
                                 string? CodeSolution2, DateTime? Solution2, string? CodeCloture2, DateTime? Cloture2);

    /// <summary>Ce qui change dans la suite, et l'avant et l'après de chaque champ (la trace).</summary>
    internal sealed record SuitePrevue(Suite Nouvelle, Dictionary<string, object?> Colonnes, Dictionary<string, string> Avant, Dictionary<string, string> Apres)
    {
        /// <summary>ForRefreshForfait (OPE_PROCEDURE_COLLECTIVE.cs:139-157) : codes de solution, code de clôture, dates de solution.</summary>
        public bool RelanceForfait => Colonnes.Keys.Any(c => c is "Solution" or "SecondeSolution" or "MotifCloture"
                                                               or "DateSolution" or "DateSecondeSolution");

        /// <summary>PRCLL_DATE_SOLUTION_AfterChangementValeur (:663-665) : la fonction des juges.</summary>
        public bool RelanceJuges => Colonnes.ContainsKey("DateSolution");
    }

    /// <summary>La colonne qui porte un champ de la suite : celle de la table neuve pour une PC, celle de RIG v2 pour une prévention.</summary>
    private static string ColonneDe(ProcedureLue p, string champ) => p.Pc ? Import.Procedures.ColonneV3("PRCLL_" + champ) : "PREVE_" + champ;

    /// <summary>La suite de la PC ou de la prévention <paramref name="p"/>, dans la transaction <paramref name="tx"/> si elle est donnée. Les colonnes
    /// absentes (base de banc) se lisent vides.</summary>
    internal static async Task<Suite> LireAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var (table, cle) = p.Pc ? ("pcol.ProcedureCollective", "Id") : ("v2.PREVENTION", "PREVE_ID_PREVE");
        string[] suffixes = ["CODE_SOLUTION", "DATE_SOLUTION", "CODE_CLOTURE", "DATE_CLOTURE", "CODE_SOLUTION_2", "DATE_SOLUTION_2", "CODE_CLOTURE_2", "DATE_CLOTURE_2"];
        var presentes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var c = new SqlCommand("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t)", cn, tx))
        {
            c.Parameters.AddWithValue("@t", table);
            await using var r = await c.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) presentes.Add(r.GetString(0));
        }
        var sql = $"SELECT {string.Join(", ", suffixes.Select(s => p.Pc || presentes.Contains(ColonneDe(p, s)) ? ColonneDe(p, s) : "NULL"))} FROM {table} WHERE {cle} = @id";
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        if (!await l.ReadAsync(ct)) return new Suite(null, null, null, null, null, null, null, null);
        string? T(int i) => l.IsDBNull(i) ? null : Convert.ToString(l.GetValue(i), CultureInfo.InvariantCulture)!.Trim() is { Length: > 0 } s ? s : null;
        DateTime? D(int i) => l.IsDBNull(i) ? null : Convert.ToDateTime(l.GetValue(i), CultureInfo.InvariantCulture);
        return new Suite(T(0), D(1), T(2), D(3), T(4), D(5), p.Pc ? T(6) : null, p.Pc ? D(7) : null);
    }

    /// <summary>La solution d'une PC se saisit sur une PC ouverte (OPE_HISTO_PC.RefreshVisibleAndAffichage :122-131) ; celle d'une prévention toujours.</summary>
    private static bool SolutionVisible(ProcedureLue p) => !p.Pc || ChampsPcV2.Ouverte(p);

    /// <summary>Les champs de la section « Suite de la PC », à leurs valeurs lues.</summary>
    internal static IEnumerable<ChampFiche> Champs(Suite s, ProcedureLue p, bool modifiable)
    {
        var solution = modifiable && SolutionVisible(p);
        yield return new(ChampCodeSolution, s.CodeSolution ?? "") { Modifiable = solution };
        yield return new(ChampDateSolution, FormeLigne.DateFiche(s.Solution)) { Modifiable = solution };
        yield return new(ChampCodeCloture, s.CodeCloture ?? "") { Modifiable = modifiable };
        yield return new(ChampDateCloture, FormeLigne.DateFiche(s.Cloture)) { Modifiable = modifiable };
        yield return new(ChampCodeSolution2, s.CodeSolution2 ?? "") { Modifiable = modifiable };
        yield return new(ChampDateSolution2, FormeLigne.DateFiche(s.Solution2)) { Modifiable = modifiable };
        yield return new(ChampCodeCloture2, s.CodeCloture2 ?? "") { Modifiable = modifiable && p.Pc };
        yield return new(ChampDateCloture2, FormeLigne.DateFiche(s.Cloture2)) { Modifiable = modifiable && p.Pc };
    }

    private static IssueGeste Rouge(string section, string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(section, libelle, message)]);

    /// <summary>
    /// La suite saisie, contrôlée AVANT toute écriture, sur <paramref name="p"/> à ses dates nouvelles (la solution se saisit sur une PC que la même saisie
    /// ouvre). Null (sans refus) si rien ne change.
    /// </summary>
    internal static async Task<(SuitePrevue? Prevue, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, ProcedureLue p, Suite lue, CancellationToken ct)
    {
        string? Saisi(string libelle) => geste.Valeur(Section, libelle)?.Trim();
        var type = p.Pc ? "PC" : "PR";
        var colonnes = new Dictionary<string, object?>(StringComparer.Ordinal);
        var avant = new Dictionary<string, string>(StringComparer.Ordinal);
        var apres = new Dictionary<string, string>(StringComparer.Ordinal);
        var nouvelle = lue;

        if (!p.Pc)
            foreach (var libelle in new[] { ChampCodeCloture2, ChampDateCloture2 })
                if (Saisi(libelle) is { Length: > 0 })
                    return (null, Rouge(Section, libelle, $"« {libelle} » ne concerne que les procédures collectives : RIG v2 ne la montre pas pour {p.EnMots}."));
        if (!SolutionVisible(p))
            foreach (var libelle in new[] { ChampCodeSolution, ChampDateSolution })
                if (Saisi(libelle) is { Length: > 0 } s && s != (libelle == ChampCodeSolution ? lue.CodeSolution ?? "" : FormeLigne.DateFiche(lue.Solution)))
                    return (null, Rouge(Section, libelle, "La solution ne se saisit que sur une PC ouverte (date de sauvegarde, d'ouverture, de rétablissement " +
                                                          $"professionnel ou de sortie de crise) : {p.EnMots} n'en a aucune."));

        // Un code : de la table de référence du bon type (PC ou PR), utilisable en saisie s'il change.
        async Task<(string? Valeur, IssueGeste? Refus)> Code(string libelle, string? ancien, string table, string tableV2, string nature)
        {
            if (Saisi(libelle) is not { } s) return (ancien, null);
            var v = s.Length == 0 ? null : s.ToUpperInvariant();
            if (v is null || v == ancien) return (v, null);
            await using var r = await geste.LireAsync(
                $"SELECT EstActif FROM {table} WHERE Code = @v AND Famille = @t",
                ct, new SqlParameter("@v", v), new SqlParameter("@t", type));
            if (!await r.ReadAsync(ct))
                return (null, Rouge(Section, libelle, $"« {v} » n'est pas {nature} {(p.Pc ? "de procédure collective" : "de prévention")} de la base du greffe ({tableV2})."));
            if (!r.GetBoolean(0))
                return (null, Rouge(Section, libelle, $"« {v} » n'est plus utilisable en saisie ({tableV2}) : choisissez une autre valeur de la liste."));
            return (v, null);
        }
        (DateTime? Valeur, IssueGeste? Refus) Date(string libelle, DateTime? ancienne)
        {
            if (Saisi(libelle) is not { } s) return (ancienne, null);
            if (s.Length == 0) return (null, null);
            return DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? (d, null) : (null, Rouge(Section, libelle, $"« {libelle} » : date illisible ({s})."));
        }

        var (cs, r1) = await Code(ChampCodeSolution, lue.CodeSolution, "pcol.Solution", "CODE_SOLUTION", "un code de solution");
        if (r1 is not null) return (null, r1);
        var (ds, r2) = Date(ChampDateSolution, lue.Solution);
        if (r2 is not null) return (null, r2);
        var (cc, r3) = await Code(ChampCodeCloture, lue.CodeCloture, "pcol.MotifCloture", "CODE_CLOTURE", "un code de clôture");
        if (r3 is not null) return (null, r3);
        var (dc, r4) = Date(ChampDateCloture, lue.Cloture);
        if (r4 is not null) return (null, r4);
        var (cs2, r5) = await Code(ChampCodeSolution2, lue.CodeSolution2, "pcol.Solution", "CODE_SOLUTION", "un code de solution");
        if (r5 is not null) return (null, r5);
        var (ds2, r6) = Date(ChampDateSolution2, lue.Solution2);
        if (r6 is not null) return (null, r6);
        var (cc2, r7) = p.Pc ? await Code(ChampCodeCloture2, lue.CodeCloture2, "pcol.MotifCloture", "CODE_CLOTURE", "un code de clôture") : (null, null);
        if (r7 is not null) return (null, r7);
        var (dc2, r8) = p.Pc ? Date(ChampDateCloture2, lue.Cloture2) : (null, null);
        if (r8 is not null) return (null, r8);
        nouvelle = new Suite(cs, ds, cc, dc, cs2, ds2, cc2, dc2);

        void Comparer(string libelle, string colonne, object? ancien, object? neuf, string avantTexte, string apresTexte)
        {
            if (Equals(ancien, neuf)) return;
            colonnes[ColonneDe(p, colonne)] = neuf;
            avant[libelle] = avantTexte;
            apres[libelle] = apresTexte;
        }
        Comparer(ChampCodeSolution, "CODE_SOLUTION", lue.CodeSolution, cs, lue.CodeSolution ?? "", cs ?? "");
        Comparer(ChampDateSolution, "DATE_SOLUTION", lue.Solution, ds, FormeLigne.DateFiche(lue.Solution), FormeLigne.DateFiche(ds));
        Comparer(ChampCodeCloture, "CODE_CLOTURE", lue.CodeCloture, cc, lue.CodeCloture ?? "", cc ?? "");
        Comparer(ChampDateCloture, "DATE_CLOTURE", lue.Cloture, dc, FormeLigne.DateFiche(lue.Cloture), FormeLigne.DateFiche(dc));
        Comparer(ChampCodeSolution2, "CODE_SOLUTION_2", lue.CodeSolution2, cs2, lue.CodeSolution2 ?? "", cs2 ?? "");
        Comparer(ChampDateSolution2, "DATE_SOLUTION_2", lue.Solution2, ds2, FormeLigne.DateFiche(lue.Solution2), FormeLigne.DateFiche(ds2));
        if (p.Pc)
        {
            Comparer(ChampCodeCloture2, "CODE_CLOTURE_2", lue.CodeCloture2, cc2, lue.CodeCloture2 ?? "", cc2 ?? "");
            Comparer(ChampDateCloture2, "DATE_CLOTURE_2", lue.Cloture2, dc2, FormeLigne.DateFiche(lue.Cloture2), FormeLigne.DateFiche(dc2));
        }
        return colonnes.Count == 0 ? (null, null) : (new SuitePrevue(nouvelle, colonnes, avant, apres), null);
    }

    /// <summary>Écrit les seules colonnes de la suite qui changent, dans la transaction du geste.</summary>
    internal static async Task EcrireAsync(GesteEnCours geste, ProcedureLue p, SuitePrevue prevue, CancellationToken ct)
    {
        var (table, cle) = p.Pc ? ("pcol.ProcedureCollective", "Id") : ("v2.PREVENTION", "PREVE_ID_PREVE");
        var paires = prevue.Colonnes.ToList();
        await geste.EcrireAsync($"UPDATE {table} SET {string.Join(", ", paires.Select((kv, i) => $"{kv.Key} = @v{i}"))} WHERE {cle} = @id", ct,
            [.. paires.Select((kv, i) => new SqlParameter($"@v{i}", kv.Value ?? DBNull.Value)), new SqlParameter("@id", p.Id)]);
    }

    // ---------------------------------------------------------------- Historique d'état ----------------------------------------------------------------

    /// <summary>Une ligne de PC_ETAT_HISTO.</summary>
    internal sealed record EtatHisto(int Id, string Code, DateTime? Date, DateTime? Creation, string Libelle);

    /// <summary>L'ajout ou la suppression saisis dans « Historique d'état ».</summary>
    internal sealed record HistoPrevu(string? CodeAjoute, DateTime? DateAjoutee, EtatHisto? Supprime);

    /// <summary>L'historique de la PC, trié comme le tableau de RIG v2 (date décroissante, InitZoneSaisie :155 ; puis création et id pour un ordre stable).
    /// Vide si la table n'existe pas (base de banc).</summary>
    internal static async Task<List<EtatHisto>> LireHistoAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var lus = new List<EtatHisto>();
        if (!p.Pc) return lus;
        const string Presence = "SELECT CASE WHEN OBJECT_ID(N'pcol.HistoriqueEtat') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID(N'pcol.EtatProcedure') IS NULL THEN 0 ELSE 1 END";
        LectureV2.ExigerLecture(Presence);
        bool histo, etats;
        await using (var t = new SqlCommand(Presence, cn, tx))
        await using (var r = await t.ExecuteReaderAsync(ct))
        {
            await r.ReadAsync(ct);
            (histo, etats) = (r.GetInt32(0) == 1, r.GetInt32(1) == 1);
        }
        if (!histo) return lus;
        var sql = $"""
            SELECT h.Id, h.EtatProcedure AS PETHT_PCETAT, h.DateEtat, h.CreeLe,
                   {(etats ? "(SELECT TOP (1) e.Libelle FROM pcol.EtatProcedure AS e WHERE e.Code = h.EtatProcedure)" : "CAST(NULL AS varchar(200))")}
            FROM pcol.HistoriqueEtat AS h WHERE h.IdProcedure = @id
            ORDER BY h.DateEtat DESC, h.CreeLe DESC, h.Id DESC
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct))
            lus.Add(new EtatHisto(l.GetInt32(0), l.GetString(1).Trim(), l.IsDBNull(2) ? null : l.GetDateTime(2), l.IsDBNull(3) ? null : l.GetDateTime(3),
                                  l.IsDBNull(4) ? "" : l.GetString(4).Trim()));
        return lus;
    }

    /// <summary>Les lignes du tableau « Historique des états » : n°, date, état (code et libellé).</summary>
    internal static string[][] Lignes(List<EtatHisto> histo)
        => [.. histo.Select((h, k) => new[] { (k + 1).ToString(CultureInfo.InvariantCulture), FormeLigne.Date(h.Date), h.Libelle.Length > 0 ? $"{h.Code} — {h.Libelle}" : h.Code })];

    /// <summary>L'ajout ou la suppression d'un état, contrôlés AVANT toute écriture (OPE_ETAT_HISTO_PC.cs:85-124). Null si rien n'est saisi.</summary>
    internal static async Task<(HistoPrevu? Prevu, IssueGeste? Refus)> PreparerHistoAsync(GesteEnCours geste, ProcedureLue p, List<EtatHisto> histo, CancellationToken ct)
    {
        var etat = (geste.Valeur(SectionHisto, ChampEtatAjoute) ?? "").Trim().ToUpperInvariant();
        var dateTexte = (geste.Valeur(SectionHisto, ChampDateEtat) ?? "").Trim();
        var numTexte = (geste.Valeur(SectionHisto, ChampNumEtat) ?? "").Trim();
        if (etat.Length == 0 && dateTexte.Length == 0 && numTexte.Length == 0) return (null, null);
        if (!p.Pc)
        {
            var libelle = etat.Length > 0 ? ChampEtatAjoute : dateTexte.Length > 0 ? ChampDateEtat : ChampNumEtat;
            return (null, Rouge(SectionHisto, libelle, $"L'historique d'état ne concerne que les procédures collectives, pas {p.EnMots}."));
        }
        EtatHisto? supprime = null;
        if (numTexte.Length > 0)
        {
            if (!int.TryParse(numTexte, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1 || n > histo.Count)
                return (null, Rouge(SectionHisto, ChampNumEtat, histo.Count == 0
                    ? $"{p.EnMots} n'a aucun état dans son historique : il n'y a rien à supprimer."
                    : $"« {numTexte} » n'est pas un n° de l'historique (de 1 à {histo.Count})."));
            supprime = histo[n - 1];
        }
        if (etat.Length == 0 && dateTexte.Length == 0) return (new HistoPrevu(null, null, supprime), null);
        // VALIDER (OPE_ETAT_HISTO_PC.cs:85-95) : la date d'abord, puis l'état.
        if (dateTexte.Length == 0) return (null, Rouge(SectionHisto, ChampDateEtat, "La date est obligatoire"));
        if (!DateTime.TryParseExact(dateTexte, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return (null, Rouge(SectionHisto, ChampDateEtat, $"« {ChampDateEtat} » : date illisible ({dateTexte})."));
        if (etat.Length == 0) return (null, Rouge(SectionHisto, ChampEtatAjoute, "L'état de la PC est obligatoire"));
        if (!(await EditionsV2.ColonnesAsync(geste, "pcol.HistoriqueEtat", ct)).Contains("EtatProcedure"))
            return (null, Rouge(SectionHisto, ChampEtatAjoute, "La base du greffe n'a pas de table PC_ETAT_HISTO : l'historique d'état ne peut pas s'y écrire."));
        // La liste des états « à sauver » (EtatsSauvables : R_PCETAT_ASAUVER = 1), utilisables en saisie (Outils.makeSqlStandard).
        await using (var r = await geste.LireAsync(
            "SELECT TOP (1) CAST(ISNULL(EstASauver, 0) AS bit), CAST(ISNULL(EstActif, 0) AS bit) FROM pcol.EtatProcedure WHERE Code = @v",
            ct, new SqlParameter("@v", etat)))
        {
            if (!await r.ReadAsync(ct) || !r.GetBoolean(0))
                return (null, Rouge(SectionHisto, ChampEtatAjoute, $"« {etat} » n'est pas un état de PC à historiser de la base du greffe (PC_ETAT, « à sauver »)."));
            if (!r.GetBoolean(1))
                return (null, Rouge(SectionHisto, ChampEtatAjoute, $"« {etat} » n'est plus utilisable en saisie (PC_ETAT) : choisissez un autre état de la liste."));
        }
        return (new HistoPrevu(etat, date, supprime), null);
    }

    /// <summary>
    /// Écrit l'ajout et la suppression saisis, puis la CONSOLIDATION de ProcedureCollective.Sauve (MajListPcEtatHisto), sur la PC telle qu'elle est
    /// écrite dans la transaction (relue ici : codes, dates, régime d'ouverture et case « Extérieure » à jour). Rend l'avant et l'après de l'historique
    /// pour la trace (vides si rien ne change). Sans table PC_ETAT_HISTO (base de banc), rien n'est fait.
    /// </summary>
    internal static async Task<(string Avant, string Apres)> EcrireHistoAsync(GesteEnCours geste, ProcedureLue p, HistoPrevu? prevu, CancellationToken ct)
    {
        if (!p.Pc || !(await EditionsV2.ColonnesAsync(geste, "pcol.HistoriqueEtat", ct)).Contains("EtatProcedure")) return ("", "");
        var lus = await LireHistoAsync(geste.Base, geste.Transaction, p, ct);
        string Texte(IEnumerable<(string Code, DateTime? Date)> l) => string.Join(" ; ", l.OrderBy(x => x.Date).ThenBy(x => x.Code, StringComparer.Ordinal)
                                                                                    .Select(x => $"{x.Code} {FormeLigne.Date(x.Date)}".Trim()));
        var avant = Texte(lus.Select(h => (h.Code, h.Date)));

        // La liste de RIG v2 en mémoire : les lignes lues, l'ajout (nouveau), la suppression (DoDelete, RemoveHisto :118-120).
        var liste = lus.Select(h => new Ligne(h.Id, h.Code, h.Date, h.Id == prevu?.Supprime?.Id)).ToList();
        if (prevu?.CodeAjoute is { } code) liste.Add(new Ligne(null, code, prevu.DateAjoutee, false));

        // MajListPcEtatHisto (:4077 : rien pour une PC extérieure), sur la PC relue dans la transaction.
        var pc = await PcAsync(geste, p.Id, ct);
        if (pc is not null && !pc.Exterieur)
            foreach (var (etat, date) in Consolider(pc, liste))
            {
                var existante = liste.FirstOrDefault(h => h.Code == etat && !h.Supprimee);
                if (existante is null) liste.Add(new Ligne(null, etat, date, false));
                else existante.Date = date;
            }

        foreach (var h in liste)
        {
            if (h.Id is { } id && h.Supprimee)
                await geste.EcrireAsync("DELETE FROM pcol.HistoriqueEtat WHERE Id = @id", ct, new SqlParameter("@id", id));
            else if (h.Id is { } idModifie && lus.First(x => x.Id == idModifie).Date != h.Date)
                await geste.EcrireAsync("UPDATE pcol.HistoriqueEtat SET DateEtat = @d WHERE Id = @id", ct,
                    new SqlParameter("@d", (object?)h.Date ?? DBNull.Value), new SqlParameter("@id", idModifie));
            else if (h.Id is null)
                // PC_ETAT_HISTO.Sauve (TableRef\PC_ETAT_HISTO.cs:87-90) : la date de création est l'heure de la sauvegarde.
                await geste.EcrireAsync("INSERT INTO pcol.HistoriqueEtat (IdProcedure, CreeLe, EtatProcedure, DateEtat) VALUES (@pc, @maintenant, @e, @d)", ct,
                    new SqlParameter("@pc", p.Id), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@e", h.Code),
                    new SqlParameter("@d", (object?)h.Date ?? DBNull.Value));
        }
        var apres = Texte(liste.Where(h => !h.Supprimee).Select(h => (h.Code, h.Date)));
        return avant == apres ? ("", "") : (avant, apres);
    }

    /// <summary>Une ligne de l'historique en mémoire (l'objet PC_ETAT_HISTO de RIG v2) : son id (null = à créer), son code, sa date, sa suppression.</summary>
    private sealed class Ligne(int? id, string code, DateTime? date, bool supprimee)
    {
        public int? Id { get; } = id;
        public string Code { get; } = code;
        public DateTime? Date { get; set; } = date;
        public bool Supprimee { get; } = supprimee;
    }

    /// <summary>Ce que MajListPcEtatHisto lit de la PC.</summary>
    private sealed record PcLue(bool Exterieur, string Solution1, DateTime? DateSolution1, string Solution2, DateTime? DateSolution2,
                                string Cloture1, DateTime? DateCloture1, string Cloture2, DateTime? DateCloture2, DateTime? Ouverture, DateTime? Sauvegarde,
                                DateTime? Retablissement, DateTime? SortieCrise, string RegimeOuverture);

    private static async Task<PcLue?> PcAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "pcol.ProcedureCollective", ct);
        string C(string c) => colonnes.Contains(c) ? c : "NULL";
        await using var r = await geste.LireAsync($"""
            SELECT EstExterieure AS PRCLL_EXTERIEUR, Solution AS PRCLL_CODE_SOLUTION, DateSolution AS PRCLL_DATE_SOLUTION, SecondeSolution AS PRCLL_CODE_SOLUTION_2, DateSecondeSolution AS PRCLL_DATE_SOLUTION_2,
                   MotifCloture AS PRCLL_CODE_CLOTURE, DateCloture AS PRCLL_DATE_CLOTURE, SecondMotifCloture AS PRCLL_CODE_CLOTURE_2, DateSecondeCloture AS PRCLL_DATE_CLOTURE_2, DateOuverture AS PRCLL_DATE_OUVERTURE,
                   DateSauvegarde AS PRCLL_DATE_SAUVEGARDE, DateRetablissementProfessionnel AS PRCLL_DATE_RETABL_PROF, DateSortieCrise AS PRCLL_DATE_TRAITEMENT_SORTIE_CRISE, RegimeOuverture AS PRCLL_REGIME_PC_OUV
            FROM pcol.ProcedureCollective WHERE Id = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        // Le « Valeur » d'une chaîne vide de RIG v2 est "" (DBString) : les StartsWith le lisent ainsi.
        string T(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
        DateTime? D(int i) => r.IsDBNull(i) ? null : Convert.ToDateTime(r.GetValue(i), CultureInfo.InvariantCulture);
        return new PcLue(!r.IsDBNull(0) && Convert.ToBoolean(r.GetValue(0), CultureInfo.InvariantCulture), T(1), D(2), T(3), D(4), T(5), D(6), T(7), D(8),
                         D(9), D(10), D(11), D(12), T(13));
    }

    /// <summary>La loi de la LJ simplifiée obligatoire (ProcedureCollective.cs:25-26).</summary>
    private static readonly DateTime DebutLoiLjso = new(2014, 7, 1), FinLoiLjso = new(2019, 11, 21);

    /// <summary>DBDateTime.ValeurNull (RigTools\SQL\DBObject.cs:531) : le « Valeur » d'une date vide dans les comparaisons de RIG v2.</summary>
    private static readonly DateTime ValeurNull = new(1800, 1, 1);

    /// <summary>
    /// MajListPcEtatHisto (ProcedureCollective.cs:4075-4515), règle par règle et dans son ordre : les états (code, date) que la PC implique. Les
    /// gardes « s'il n'existe pas déjà un état similaire à la même date » lisent la liste en mémoire (<paramref name="liste"/>, ListePCEtatHistos).
    /// </summary>
    private static List<(string Etat, DateTime? Date)> Consolider(PcLue pc, List<Ligne> liste)
    {
        var tmp = new List<(string, DateTime?)>();
        string s1 = pc.Solution1, s2 = pc.Solution2, c1 = pc.Cloture1, c2 = pc.Cloture2, regime = pc.RegimeOuverture;
        bool liji = s1.StartsWith("LIJI", StringComparison.Ordinal) || s2.StartsWith("LIJI", StringComparison.Ordinal);    // AEteEnLIJI :1472-1480
        bool lj = s1.StartsWith("LJ", StringComparison.Ordinal) || s2.StartsWith("LJ", StringComparison.Ordinal);          // AEteEnLJ :1485-1493
        // AEteEnLJ_et_EnCS_LeMemeJour (:1497-1513) : faux dès qu'une des deux solutions ne commence pas par CS (tel quel dans RIG v2).
        bool ljCsMemeJour = lj && s1.StartsWith("CS", StringComparison.Ordinal) && s2.StartsWith("CS", StringComparison.Ordinal)
            && (s1.StartsWith("LJ", StringComparison.Ordinal) ? pc.DateSolution1 : pc.DateSolution2) == (s1.StartsWith("CS", StringComparison.Ordinal) ? pc.DateSolution1 : pc.DateSolution2);
        bool Loi(DateTime? d) => (d ?? ValeurNull) >= DebutLoiLjso && (d ?? ValeurNull) <= FinLoiLjso;
        bool DejaLeMemeJour(DateTime? d, params string[] codes) => liste.Any(h => h.Date == d && codes.Contains(h.Code));
        bool R578 = regime is "5" or "7" or "8", R57 = regime is "5" or "7", R8 = regime == "8";
        DateTime? SolLiji() => s1.StartsWith("LIJI", StringComparison.Ordinal) ? pc.DateSolution1 : pc.DateSolution2;
        DateTime? SolLj() => s1.StartsWith("LJ", StringComparison.Ordinal) ? pc.DateSolution1 : pc.DateSolution2;
        DateTime? SolCs() => s1.StartsWith("CS", StringComparison.Ordinal) ? pc.DateSolution1 : pc.DateSolution2;
        void Ajouter(string etat, DateTime? date) => tmp.Add((etat, date));

        // CLOTURE (:4081-4166).
        if (c1 == "CEP" || c2 == "CEP") Ajouter("CEP", c1 == "CEP" ? pc.DateCloture1 : pc.DateCloture2);
        if (c1 == "CIA" || c2 == "CIA") Ajouter("CIA", c1 == "CIA" ? pc.DateCloture1 : pc.DateCloture2);
        if (c1 == "CLORP" || c2 == "CLORP") Ajouter("CLORP", pc.DateCloture1);
        if (c1 == "EPTSC" || c2 == "EPTSC") Ajouter("EXPLTSC", pc.DateCloture1);
        if (c1 == "CTSCA" || c2 == "CTSCA") Ajouter("CLOTSC", pc.DateCloture1);
        if (c1 == "RPTSC" || c2 == "RPTSC") Ajouter("RPLTSC", pc.DateCloture1);
        if (c1 == "EPLCT" || c2 == "EPLCT") Ajouter("EXPLRED", c1 == "EPLCT" ? pc.DateCloture1 : pc.DateCloture2);
        if (c1 == "EPLSA" || c2 == "EPLSA") Ajouter("EXPLS", c1 == "EPLSA" ? pc.DateCloture1 : pc.DateCloture2);
        if (c1 == "FSADB" || c2 == "FSADB") Ajouter("FINSAUV", c1 == "FSADB" ? pc.DateCloture1 : pc.DateCloture2);
        if (c1 is "CLORJ" or "FINRJ" or "FRJDB" || c2 is "CLORJ" or "FINRJ" or "FRJDB") Ajouter("FINRED", c1 is "CLORJ" or "FINRJ" or "FRJDB" ? pc.DateCloture1 : pc.DateCloture2);

        // OUVERTURE DIRECTE (:4168-4232).
        if (pc.Retablissement is not null) Ajouter("RP", pc.Retablissement);
        if (pc.Sauvegarde is not null && pc.Retablissement is null) Ajouter("SAUV", pc.Sauvegarde);
        if (pc.SortieCrise is not null) Ajouter("TSC", pc.SortieCrise);
        if (pc.Ouverture is not null && pc.Sauvegarde is null && pc.Retablissement is null && pc.SortieCrise is null && !liji) Ajouter("RJ", pc.Ouverture);
        if (liji && !R578 && pc.Retablissement is null && pc.SortieCrise is null) Ajouter("LJ", SolLiji());
        if (liji && pc.Retablissement is null && pc.SortieCrise is null && R57)
        {
            var d = SolLiji();
            if (Loi(d)) Ajouter("LJSO", d);
            else if (!DejaLeMemeJour(d, "LJSO", "LJSF", "LJS12", "LJS6")) Ajouter("LJS6", d);
        }
        if (liji && R8 && pc.Retablissement is null && pc.SortieCrise is null) { var d = SolLiji(); Ajouter(Loi(d) ? "LJSF" : "LJS12", d); }

        // OUVERTURE dans TSC (:4234-4283).
        if (pc.Ouverture is not null && pc.Sauvegarde is null && pc.Retablissement is null && pc.SortieCrise is not null && !liji) Ajouter("RJTSC", pc.Ouverture);
        if (liji && !R578 && pc.SortieCrise is not null) Ajouter("LJTSC", SolLiji());
        if (liji && R57 && pc.Ouverture is null && pc.SortieCrise is not null)
        {
            var d = SolLiji();
            if (Loi(d)) Ajouter("LJS6TSC", d);
            else if (!DejaLeMemeJour(d, "LJS6TSC", "LJS12TSC")) Ajouter("LJS6TSC", d);
        }
        if (liji && R8 && pc.Ouverture is null && pc.SortieCrise is not null) Ajouter("LJS12TSC", SolLiji());

        // FAUSSE OUVERTURE, suite d'un rétablissement professionnel (:4285-4318).
        if (liji && !R578 && pc.Retablissement is not null) Ajouter("CRPLJ", SolLiji());
        if (liji && R57 && pc.Retablissement is not null) { var d = SolLiji(); Ajouter(Loi(d) ? "CRPLJSO" : "CRPLJS6", d); }
        if (liji && R8 && pc.Retablissement is not null) { var d = SolLiji(); Ajouter(Loi(d) ? "CRPLJSF" : "CRPLJS12", d); }

        // PLAN et CONVERSION (:4324-4510).
        if ((s1.StartsWith("CS", StringComparison.Ordinal) && s1 != "CSP" && !ljCsMemeJour) || (s2.StartsWith("CS", StringComparison.Ordinal) && s2 != "CSP" && !ljCsMemeJour))
            Ajouter("PLCS", SolCs());
        // La condition de RIG v2 (:4336-4338), parenthèses comprises : (s1 CS hors « CPS » avec date) || ((s2 CS hors « CPS ») && date 2).
        var csDate = (s1.StartsWith("CS", StringComparison.Ordinal) && s1 != "CPS" && pc.DateSolution1 is not null)
                     || (s2.StartsWith("CS", StringComparison.Ordinal) && s2 != "CPS" && pc.DateSolution2 is not null);
        if (csDate && ljCsMemeJour && !R578) Ajouter("PLCSLJ", SolCs());
        if (csDate && ljCsMemeJour && R57)
        {
            var d = SolCs();
            if (Loi(d)) Ajouter("PLCSLJSO", d);
            else if (!DejaLeMemeJour(d, "PLCSLJSO", "PLCSLJSF", "PLCSLJS12", "PLCSLJS6")) Ajouter("PLCSLJS6", d);
        }
        if (csDate && ljCsMemeJour && R8) { var d = SolCs(); Ajouter(Loi(d) ? "PLCSLJSF" : "PLCSLJS12", d); }
        if (s1 == "CSP" || s2 == "CSP") Ajouter(ljCsMemeJour ? "PLCSPARTLJ" : "PLCSPART", s1 == "CSP" ? pc.DateSolution1 : pc.DateSolution2);
        if (s1 == "CT" || s2 == "CT") Ajouter("PLRED", s1 == "CT" ? pc.DateSolution1 : pc.DateSolution2);
        if (s1 == "PLSAU" || s2 == "PLSAU") Ajouter("PLS", pc.DateSolution1);
        if (s1 == "PLTSC" || s2 == "PLTSC") Ajouter("PLTSC", pc.DateSolution1);
        if (pc.Sauvegarde is not null && pc.Ouverture is not null && !liji) Ajouter("CSRJ", pc.Ouverture);
        if (pc.Ouverture is not null && !liji && lj && !ljCsMemeJour && !R578) Ajouter("CRLJ", SolLj());
        if (pc.Ouverture is not null && !liji && lj && !ljCsMemeJour && R57)
        {
            var d = SolLj();
            if (Loi(d)) Ajouter("CRLJSO", d);
            else if (!DejaLeMemeJour(d, "CRLJSO", "CRLJSF", "CRLJS12", "CRLJS6")) Ajouter("CRLJS6", d);
        }
        if (pc.Ouverture is not null && !liji && lj && !ljCsMemeJour && R8) { var d = SolLj(); Ajouter(Loi(d) ? "CRLJSF" : "CRLJS12", d); }
        if (pc.Sauvegarde is not null && pc.Ouverture is null && !liji && lj && !R578) Ajouter("CSLJ", SolLj());
        if (pc.Sauvegarde is not null && pc.Ouverture is null && !liji && lj && R57)
        {
            var d = SolLj();
            if (Loi(d)) Ajouter("CSLJSO", d);
            else if (!DejaLeMemeJour(d, "CSLJSO", "CSLJSF", "CSLJS12", "CSLJS6")) Ajouter("CSLJS6", d);
        }
        if (pc.Sauvegarde is not null && pc.Ouverture is null && !liji && lj && R8) { var d = SolLj(); Ajouter(Loi(d) ? "CSLJSF" : "CSLJS12", d); }
        return tmp;
    }
}

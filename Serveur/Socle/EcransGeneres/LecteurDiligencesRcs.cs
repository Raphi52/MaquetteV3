using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Diligences RCS » (PROC_MDIL) : les diligences des dossiers du registre,
/// une recherche par dossier, nature et etat de relance, et la FICHE d'une diligence. Modes d'emploi : LecteurEcran.cs,
/// EcrivainDiligencesRcs.cs. Plan « RIG v3 100 % fonctionnel », lot 3, 26/11/2026.
///
/// SOURCE (ancien RIG) : PROC_MDIL (D:\RigApplication\Source\RIG\DLL\Processus\SURVEILLANCES\PROC_MDIL\PROC_MDIL, fiche
/// proc_mdil.md) ouvre UN dossier RCS et charge TOUTES ses diligences, une etape OPE_DILIGENCE_RCS chacune (PROC_MDIL.cs:20-31) ;
/// il n'en cree aucune (MetierCardinaliteMaximum = nombre existant, :27).
///
/// FILTRE DE LA LISTE : les diligences d'un dossier, comme DossierRCS.DiligencesRcs (DiligenceRcs.GetDiligencesRcsByDossier,
/// DiligenceRcs.cs:220-241) : rattachees au dossier par leur action (ACTION_RCS.ACTRC_ID_DSRCS, ici rcs.Action), ou
/// par un exercice (EXERCICE.EXRCC_ID_DSRCS, la diligence de comptes annuels). Aucun autre filtre : MDIL ne restreint ni la
/// nature ni l'etat (CheckTypeDossier rend toujours vide, PROC_MDIL.cs:33-35). ORDRE : numero de gestion du dossier
/// decroissant, puis diligence (identifiant), comme l'ordre de chargement de la V2.
///
/// GROUPES (descripteur) : « Avec relance » = la diligence a au moins une relance (RELANCE_RCS.RLCRC_ID_DLGRC, la liste
/// opeRelanceRCs, OPE_DILIGENCE_RCS.cs:44) ; « Sans relance » sinon.
///
/// REGLE D'ETAT : « Modifiée » (Validee) quand cet ecran a enregistre la diligence (geste « a modifie » au journal des gestes,
/// soc.Journal) ; « À modifier » (AFaire) sinon. « Sans diligence » (un dossier sans diligence, que la V2 ouvre en lecture
/// seule, PROC_MDIL.cs:21-24) n'a pas de ligne : la liste est faite de diligences. La demande MDIL n'est qu'une trace
/// (MetierFacture = false, PROC_MDIL.Designer.cs:64).
///
/// RECHERCHE (IRechercheEcran) : « Numéro de dossier RCS » (numero de gestion, blancs retires) ; « Nature de la diligence »
/// et « État de la relance » : le code ou le libelle (NATURE_DILIGENCE, ETAT_RELANCE). Le champ de recherche cherche la
/// denomination, le SIREN ou le numero de gestion.
///
/// FICHE (IFicheEcran) : les zones de OPE_DILIGENCE_RCS (OPE_DILIGENCE_RCS.cs:28-34, titres du Designer) en codes, telles
/// que la V2 les enregistre ; Paramètres : DILIGENCE_RCS_PARAMETRE de la diligence (OPE_DILIGENCE_RCS_PARAM.cs:29-33) ;
/// Relances : RELANCE_RCS (OPE_RELANCE_RCS.cs:27-33).
///
/// VERROU : aucun. PROC_MDIL ne verrouille pas le dossier (aucun Lock ni GetLock dans PROC_MDIL).
/// </summary>
internal sealed class LecteurDiligencesRcs : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_MDIL";

    /// <summary>Les groupes du descripteur, au mot pres.</summary>
    internal const string AvecRelance = "Avec relance", SansRelance = "Sans relance";

    /// <summary>Les criteres du descripteur cherches dans la base.</summary>
    internal const string CritereDossier = "Numéro de dossier RCS", CritereNature = "Nature de la diligence", CritereRelance = "État de la relance";

    /// <summary>Les sections et champs de la fiche, aux titres et libelles du descripteur (ModifierAffaire.cs).</summary>
    internal const string SectionDiligence = "Diligence", SectionEtat = "État", SectionRegularisation = "Régularisation",
                          SectionParametres = "Paramètres", SectionRelances = "Relances", SectionAction = "Action RCS";

    internal const string ChampOrigine = "Origine de l'information", ChampNature = "Nature de la diligence", ChampMotif = "Motif de la diligence",
                          ChampEtatDiligence = "État de la diligence", ChampEtatRelance = "État de la relance",
                          ChampDateRegularisation = "Date de régularisation", ChampValeurAttendue = "Valeur attendue",
                          ChampParametres = "Paramètres de la nature", ChampRelances = "Relances de la diligence",
                          ChampCodeProcessus = "Code processus", ChampEtatAction = "État de l'action";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDossier, CritereNature, CritereRelance];

    // Le dossier de la diligence : par son action, sinon par un exercice (DiligenceRcs.cs:224-233).
    internal const string Dossier = """
        LEFT JOIN rcs.Action AS a ON a.Id = g.IdActionRcs
        OUTER APPLY (SELECT TOP (1) ex.IdDossier FROM rcs.Exercice AS ex WHERE ex.IdDiligence = g.Id
                     ORDER BY ex.Id) AS x
        JOIN rcs.Dossier AS s ON s.Id = COALESCE(a.IdDossier, x.IdDossier)
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        """;

    // fix-ok: lot 56 (plan-0b5d53ce, 14/12/2026) -- cause mesuree de la liste lente (57 s a la reception du lot 12) : pour CHAQUE diligence, la
    // liste relisait rcs.Exercice (OUTER APPLY TOP 1), v2.RELANCE_RCS (COUNT) et soc.Journal (EXISTS), trois tables que la copie V3 n'indexe pas
    // sur ces colonnes (RIG v2 les indexe : EXERCICE.sql:36-37 IDX_EXRCC_ID_DLGRC, RELANCE_RCS.sql:28 IDX_RLCRC_ID_DLGRC ; la V3 n'a que leurs
    // cles primaires) ; et COUNT(*) OVER () fait calculer toutes les lignes avant le TOP. Le cout croissait comme diligences x exercices.
    // La liste les regroupe une seule fois (le premier exercice de chaque diligence, ses relances, les diligences modifiees par cet ecran)
    // et les joint : meme resultat, un passage par table. MESURE (14/12/2026, base jetable aux volumes de RIG_DEV lus par le chef :
    // 156 699 diligences, 648 368 exercices dont 115 597 d'une diligence, 213 827 relances, 1 522 930 actions, 210 873 dossiers ; SQL Server
    // 2022, MAXDOP 1, cache vide, deux passages) : journal de 300 000 gestes, 2,1 a 2,3 s avant, 0,42 a 0,62 s apres ; journal de 3 000 000
    // de gestes, 13,7 a 15,5 s avant, 0,89 a 0,92 s apres ; les 200 lignes et le total (156 699) identiques, aucun ecart. L'ancienne requete
    // croissait avec le journal, que chaque geste de chaque agent allonge. La fiche d'UNE diligence garde la jointure Dossier (une ligne).
    private const string DossierListe = """
        LEFT JOIN rcs.Action AS a ON a.Id = g.IdActionRcs
        LEFT JOIN (SELECT ex.IdDiligence AS EXRCC_ID_DLGRC, MIN(ex.Id) AS Premier FROM rcs.Exercice AS ex
                   WHERE ex.IdDiligence IS NOT NULL GROUP BY ex.IdDiligence) AS px ON px.EXRCC_ID_DLGRC = g.Id
        LEFT JOIN rcs.Exercice AS x ON x.Id = px.Premier
        JOIN rcs.Dossier AS s ON s.Id = COALESCE(a.IdDossier, x.IdDossier)
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        """;

    /// <summary>Les deux listes fermees de RIG v2 (ETAT_DILIGENCE, ETAT_RELANCE), bornees par un CHECK de rcs.Diligence (RCS-002) : leurs libelles, au mot
    /// pres. L'etat « N », qu'une diligence de RIG_DEV porte hors de ces listes, n'a pas de libelle, comme en V2.</summary>
    internal static readonly (string Code, string Libelle)[] EtatsDiligence = [("1", "en cours"), ("8", "clos non régularisé"), ("9", "clos régularisé")];

    /// <summary>L'état de la relance d'une diligence : <see cref="EtatsDiligence"/>.</summary>
    internal static readonly (string Code, string Libelle)[] EtatsRelance =
    [
        ("0", "Non pertinent"), ("1", "A faire 1ère relance"), ("2", "1ère relance faite"), ("3", "A faire 2ème relance"), ("4", "2ème relance faite"),
        ("5", "A faire 3ème phase"), ("6", "3ème phase faite"), ("8", "4ème phase faite"),
    ];

    /// <summary>L'état d'une action RCS (ETAT_ACTION de RIG v2, ses trois lignes) : rcs.Action n'en prend pas d'autre.</summary>
    internal static readonly (string Code, string Libelle)[] EtatsAction = [("1", "Action répertoriée"), ("2", "Action validée"), ("3", "Action clôturée")];

    private static string EnSql((string Code, string Libelle)[] liste) => $"(VALUES {string.Join(", ", liste.Select(e => $"(N'{e.Code}', N'{e.Libelle}')"))})";

    private static readonly string Requete = $"""
        SELECT TOP (@plafond) g.Id, g.NatureDiligence, n.Libelle AS LibelleNature, ed.Libelle AS LibelleEtatDiligence,
               er.Libelle AS LibelleEtatRelance, s.NumeroGestion, s.Siren, e.Denomination, ISNULL(rel.Relances, 0) AS Relances,
               CASE WHEN jm.IdObjet IS NULL THEN 0 ELSE 1 END AS Modifiee,
               COUNT(*) OVER () AS Total
        FROM rcs.Diligence AS g
        {DossierListe}
        LEFT JOIN rcs.NatureDiligence AS n ON n.Code = g.NatureDiligence
        LEFT JOIN {EnSql(EtatsDiligence)} AS ed (Code, Libelle) ON ed.Code = g.EtatDiligence
        LEFT JOIN {EnSql(EtatsRelance)} AS er (Code, Libelle) ON er.Code = g.EtatRelance
        LEFT JOIN (SELECT r.IdDiligence, COUNT(*) AS Relances FROM rcs.Relance AS r GROUP BY r.IdDiligence) AS rel
               ON rel.IdDiligence = g.Id
        LEFT JOIN (SELECT DISTINCT j.IdObjet FROM soc.Journal AS j WHERE j.Ecran = @ecran AND j.Verbe = 'a modifie') AS jm
               ON jm.IdObjet = CONVERT(varchar(40), g.Id)
        WHERE 1 = 1 /*recherche*/
        ORDER BY s.NumeroGestion DESC, g.Id
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*recherche*/", ""), Ligne, ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@ecran", EcrivainDiligencesRcs.NomEcran));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var parametres = new List<SqlParameter> { new("@plafond", plafond), new("@ecran", EcrivainDiligencesRcs.NomEcran) };
        var filtres = new List<string>();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtres.Add("(e.Denomination LIKE @texte OR s.Siren LIKE @texteNumero OR s.NumeroGestion LIKE @texteNumero)");
            parametres.Add(new SqlParameter("@texte", FormeLigne.Contient(recherche.Texte)));
            parametres.Add(new SqlParameter("@texteNumero", FormeLigne.Contient(recherche.Texte.Replace(" ", "", StringComparison.Ordinal))));
        }
        if (recherche.Critere(CritereDossier) is { } dossier)
        {
            filtres.Add("s.NumeroGestion LIKE @dossier");
            parametres.Add(new SqlParameter("@dossier", FormeLigne.Contient(dossier.Replace(" ", "", StringComparison.Ordinal))));
        }
        if (recherche.Critere(CritereNature) is { } nature)
        {
            filtres.Add("(g.NatureDiligence LIKE @nature OR n.Libelle LIKE @nature)");
            parametres.Add(new SqlParameter("@nature", FormeLigne.Contient(nature)));
        }
        if (recherche.Critere(CritereRelance) is { } relance)
        {
            filtres.Add("(g.EtatRelance LIKE @relance OR er.Libelle LIKE @relance)");
            parametres.Add(new SqlParameter("@relance", FormeLigne.Contient(relance)));
        }
        var sql = Requete.Replace("/*recherche*/", filtres.Count == 0 ? "" : " AND " + string.Join(" AND ", filtres));
        return LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, [.. parametres]);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var relances = r["Relances"] is int k ? k : 0;
        var nature = FormeLigne.Texte(r, "LibelleNature") is { Length: > 0 } libelle ? libelle : FormeLigne.Texte(r, "NatureDiligence");
        var precisions = FormeLigne.Joindre(
            $"Dossier RCS {FormeLigne.NumeroGestion(FormeLigne.Texte(r, "NumeroGestion"))}", nature,
            FormeLigne.Texte(r, "LibelleEtatDiligence"),
            relances == 0 ? "non relancée" : $"{relances} relance{(relances > 1 ? "s" : "")}");
        var modifiee = Convert.ToInt32(r["Modifiee"], CultureInfo.InvariantCulture) == 1;
        return new LigneLue(FormeRelance.NomDossier(r), precisions, relances > 0 ? AvecRelance : SansRelance, modifiee ? "Validee" : "AFaire", [])
        {
            Id = FormeLigne.Texte(r, "Id"),
        };
    }

    // ------------------------------------------------------------------ LA FICHE

    /// <summary>La diligence : ses zones (en codes, comme la V2 les enregistre) et son dossier.</summary>
    internal sealed record DiligenceLue(int Id, string Dossier, string Origine, string Nature, string Motif, string EtatDiligence,
                                        string EtatRelance, DateTime? Regularisation, string ValeurAttendue, int? IdParametre,
                                        int? IdAction = null, string CodeProcessus = "", string EtatAction = "")
    {
        /// <summary>Les valeurs de la fiche, par champ, au format d'une fiche.</summary>
        public IReadOnlyDictionary<string, string> Valeurs => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ChampOrigine] = Origine, [ChampNature] = Nature, [ChampMotif] = Motif, [ChampEtatDiligence] = EtatDiligence,
            [ChampEtatRelance] = EtatRelance, [ChampDateRegularisation] = FormeLigne.DateFiche(Regularisation),
            [ChampValeurAttendue] = ValeurAttendue, [ChampCodeProcessus] = CodeProcessus, [ChampEtatAction] = EtatAction,
        };
    }

    /// <summary>La diligence <paramref name="id"/>, lue sur <paramref name="cn"/> (dans la transaction d'un geste si
    /// <paramref name="tx"/>, verrouillee en ecriture jusqu'a sa fin) ; null si elle n'existe pas ou n'a pas de dossier.</summary>
    internal static async Task<DiligenceLue?> LireDiligenceAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        var sql = $"""
            SELECT g.OrigineInformation, g.NatureDiligence, g.MotifDiligence, g.EtatDiligence, g.EtatRelance,
                   g.DateRegularisation, g.ValeurAttendue, g.IdParametreDiligence, s.NumeroGestion,
                   a.Id AS IdAction, a.CodeProcessus, a.EtatAction
            FROM rcs.Diligence AS g {(tx is null ? "" : "WITH (UPDLOCK, HOLDLOCK)")}
            {Dossier}
            WHERE g.Id = @id
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new DiligenceLue(id, FormeLigne.NumeroGestion(FormeLigne.Texte(r, "NumeroGestion")), FormeLigne.Texte(r, "OrigineInformation"),
            FormeLigne.Texte(r, "NatureDiligence"), FormeLigne.Texte(r, "MotifDiligence"), FormeLigne.Texte(r, "EtatDiligence"),
            FormeLigne.Texte(r, "EtatRelance"), FormeLigne.DateDe(r, "DateRegularisation"),
            r["ValeurAttendue"] is string v ? v : "", r["IdParametreDiligence"] is int p ? p : null,
            r["IdAction"] is int a ? a : null, FormeLigne.Texte(r, "CodeProcessus"), FormeLigne.Texte(r, "EtatAction"));
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        if (await LireDiligenceAsync(baseGreffe, null, n, ct) is not { } d) return null;
        ChampFiche Champ(string libelle) => new(libelle, d.Valeurs[libelle]) { Modifiable = true };
        return new FicheEcran(Procedure, id, $"Diligence {d.Nature} du dossier {d.Dossier}",
        [
            new SectionFiche(SectionDiligence, [Champ(ChampOrigine), Champ(ChampNature), Champ(ChampMotif)]),
            new SectionFiche(SectionEtat, [Champ(ChampEtatDiligence), Champ(ChampEtatRelance)]),
            new SectionFiche(SectionRegularisation, [Champ(ChampDateRegularisation), Champ(ChampValeurAttendue)]),
            new SectionFiche(SectionParametres, [await ParametresAsync(baseGreffe, d.IdParametre, ct)]),
            new SectionFiche(SectionRelances, [await RelancesAsync(baseGreffe, n, ct)]),
            // L'action RCS de la diligence (OPE_ACTION_RCS : ACTRC_CODE_PROSS, ACTRC_ETAT_ACTION, obligatoires) ; une diligence sans action
            // (rattachee a son dossier par un exercice) n'en a pas a modifier. Lot 12 du plan-0b5d53ce.
            new SectionFiche(SectionAction,
                [new(ChampCodeProcessus, d.CodeProcessus) { Modifiable = d.IdAction is not null }, new(ChampEtatAction, d.EtatAction) { Modifiable = d.IdAction is not null }]),
        ]);
    }

    // PARAMETRES : les cases et le taux de OPE_DILIGENCE_RCS_PARAM (OPE_DILIGENCE_RCS_PARAM.cs:29-33), titres du Designer
    // (OPE_DILIGENCE_RCS_PARAM.Designer.cs:83-120) ; aucune ligne sans parametre (opeDiligenceRcsParam masquee, OPE_DILIGENCE_RCS.cs:39-41).
    private static async Task<ChampFiche> ParametresAsync(SqlConnection cn, int? idParametre, CancellationToken ct)
    {
        var lignes = new List<string[]>();
        if (idParametre is { } idp)
        {
            await using var r = await LectureV2.LireAsync(cn, """
                SELECT NonDistribue, AAstreinte, CONVERT(float, TauxAstreinte) AS TauxAstreinte, Npai, AEditionsDifferees
                FROM rcs.ParametreDiligence WHERE Id = @id
                """, ct, new SqlParameter("@id", idp));
            if (await r.ReadAsync(ct))
            {
                string Ouinon(string c) => r[c] is true ? "oui" : r[c] is false ? "non" : FormeLigne.Texte(r, c);
                lignes.Add(["Si non réclamé, refusé ou incomplet", Ouinon("NonDistribue")]);
                lignes.Add(["Avec astreinte", Ouinon("AAstreinte")]);
                lignes.Add(["Taux d'astreinte", FormeLigne.Texte(r, "TauxAstreinte")]);
                lignes.Add(["Traitement NPAI", Ouinon("Npai")]);
                lignes.Add(["Editions en différé", Ouinon("AEditionsDifferees")]);
            }
        }
        return new ChampFiche(ChampParametres, "") { Colonnes = ["Paramètre", "Valeur"], Lignes = [.. lignes] };
    }

    // RELANCES : par numero d'ordre (OPE_RELANCE_RCS.cs:27-33, titres du Designer :82-131).
    private static async Task<ChampFiche> RelancesAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        var lignes = new List<string[]>();
        await using var r = await LectureV2.LireAsync(cn, """
            SELECT NumeroOrdre, DateRelance, TypeRelance, DateLimite
            FROM rcs.Relance WHERE IdDiligence = @id ORDER BY NumeroOrdre, Id
            """, ct, new SqlParameter("@id", id));
        while (await r.ReadAsync(ct))
            lignes.Add([FormeLigne.Texte(r, "NumeroOrdre"), FormeLigne.Date(FormeLigne.DateDe(r, "DateRelance")),
                        FormeLigne.Texte(r, "TypeRelance"), FormeLigne.Date(FormeLigne.DateDe(r, "DateLimite"))]);
        return new ChampFiche(ChampRelances, "") { Colonnes = ["N° ordre", "Date relance", "Type relance", "Date limite"], Lignes = [.. lignes] };
    }
}

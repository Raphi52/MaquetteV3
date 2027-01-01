using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES LIGNES DU BODACC DE L'EXPRESSO (lot 26 du plan-0b5d53ce, 11/12/2026 ; descripteurs : Pont/EcransGeneres/ExpressoExpertises.cs ;
/// gestes : EcrivainBodaccExpresso.cs). Mode d'emploi : LecteurEcran.cs.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso :
///   - « Gestion du BODACC » (PROC_BODACCGESTION) : frmBODACCGestion.frm RequeteChargement (:68-104) -- à payer : les annonces facturées
///     (BDCCR_NUM_FACTURE non nul et positif) sans paiement (BODACC_PAIEMENT), dont la date de facture est dans la période, par facture, date
///     et type (la 1re lettre de BDCCR_TYPE_BODACC), la somme de BDCCR_MONTANT_FACTURE ; payées : les paiements, par date de facture ou de
///     paiement (optDateFacture) ; non facturées : les annonces sans facture, par jour d'envoi et type, la somme de BDCCR_COUT_BODACC.
///     Une ligne de somme nulle ou négative n'est pas montrée (CmdCharger_Click :47). Période par défaut : du 1er du mois six mois avant, à
///     aujourd'hui (Form_Load :385-386). Le numéro de facture est un texte (varchar(9)) : « BDCCR_NUM_FACTURE > 0 » de la V2, qui le convertit
///     en nombre, se lit TRY_CONVERT (une facture non numérique est écartée au lieu d'arrêter la requête) ;
///   - « Relevé BODACC » (PROC_RELVEBOD) : FrmReleveBodacc.frm m_InsererLigneGreffe (:179-636) et m_RenvoieBodacc (:637-662) -- les
///     annonces publiées dans le trimestre (BDCCR_DATE_PUBLICITE du 1er jour 00:00 au dernier 23:59:59, cmdImprimer_Click :49-62), comptées
///     par type (A, B, C, P : BDCCR_TYPE_BODACC LIKE 'X%'), gratuites (BDCCR_COUT_BODACC = 0) ou payantes, initiales (BDCCR_TYPE_ANNONCE = 'C')
///     ou rectificatives, reversées (BDCCR_CONTROLE_QUALITE nul) ou non ; deux lignes, « G » (gratuites) et « P » (payantes).
/// ÉTATS (règle écrite) : une annonce non facturée -> AFaire, une facture à payer -> EnCours, payée -> Validee ; une ligne du relevé sans
///   annonce -> AFaire, avec des annonces sans rectificatif -> EnCours, avec des rectificatifs -> Validee.
/// </summary>
internal sealed class LecteurGestionBodacc : IRechercheEcran
{
    public string Procedure => "PROC_BODACCGESTION";

    internal const string ParamFactures = "Factures", ParamDu = "Du", ParamAu = "Au", ParamDatePayees = "Date des payées";
    internal const string APayer = "À payer", Payees = "Payées", NonFacturees = "Non facturées";

    internal const string CritereFacture = "N° de facture";

    // Les critères de la liste sont des saisies de l'écran (ParametresCherchent), lues ici comme critères ; le numéro de facture filtre la liste.
    public IReadOnlyCollection<string> Criteres { get; } = [CritereFacture];

    /// <summary>Les critères lus : l'option (à payer par défaut, Form_Load), la période, la date des payées (facture par défaut).</summary>
    internal sealed record Choix(string Option, DateTime Du, DateTime Au, bool ParPaiement);

    internal static Choix Lire(RechercheEcran r, DateTime aujourdhui)
    {
        var option = r.Critere(ParamFactures) switch
        {
            var o when o is not null && o.StartsWith("Pay", StringComparison.OrdinalIgnoreCase) => Payees,
            var o when o is not null && o.StartsWith("Non", StringComparison.OrdinalIgnoreCase) => NonFacturees,
            _ => APayer,
        };
        var du = (CriteresConsultation.Date(r.Critere(ParamDu)) ?? new DateTime(aujourdhui.Year, aujourdhui.Month, 1).AddMonths(-6)).Date;
        var au = (CriteresConsultation.Date(r.Critere(ParamAu)) ?? aujourdhui).Date;
        return new Choix(option, du, au, r.Critere(ParamDatePayees)?.Contains("paiement", StringComparison.OrdinalIgnoreCase) == true);
    }

    private static (string Du, string Au) Bornes(Choix c) => ($"'{c.Du:yyyy-MM-dd} 00:00:00'", $"CONVERT(DATETIME,'{c.Au:yyyy-MM-dd} 23:59:59',102)");

    /// <summary>Les factures ou les envois que l'option demande (RequeteChargement, :68-104), dans la base du greffe.</summary>
    internal static string Requete(Choix c)
    {
        const string Type = "LEFT(a.TypeAnnonce, 1)";
        var (du, au) = Bornes(c);
        return c.Option switch
        {
            Payees => $"""
                SELECT {Type} AS TypeBod, p.NumeroFactureBodacc AS NUM_FACTURE, a.DateFacture AS DATEREQ, COUNT(*) AS nb, ROUND(p.Montant, 2) AS SommeFacture, p.PayeLe AS DatePaiement,
                       p.NumeroTitre AS NumTitre, p.NumeroPiece AS NumPiece
                FROM edi.Annonce AS a JOIN edi.PaiementAnnonce AS p ON a.NumeroFacture = p.NumeroFactureBodacc
                WHERE a.Support = N'Bodacc' AND {(c.ParPaiement ? "p.PayeLe" : "a.DateFacture")} BETWEEN {du} AND {au}
                GROUP BY p.NumeroFactureBodacc, a.DateFacture, {Type}, p.PayeLe, p.NumeroTitre, p.NumeroPiece, ROUND(p.Montant, 2)
                ORDER BY {(c.ParPaiement ? "p.PayeLe" : "a.DateFacture")} DESC, p.NumeroFactureBodacc, {Type}
                """,
            NonFacturees => $"""
                SELECT {Type} AS TypeBod, a.NumeroFacture AS NUM_FACTURE, a.EnvoyeeLe AS DATEREQ, COUNT(*) AS nb, ROUND(SUM(a.Cout), 2) AS SommeFacture, '' AS DatePaiement, '' AS NumTitre, '' AS NumPiece
                FROM edi.Annonce AS a
                WHERE a.Support = N'Bodacc' AND a.NumeroFacture IS NULL AND a.EnvoyeeLe BETWEEN {du} AND {au}
                GROUP BY a.NumeroFacture, {Type}, a.EnvoyeeLe ORDER BY a.EnvoyeeLe, {Type}
                """,
            _ => $"""
                SELECT {Type} AS TypeBod, a.NumeroFacture AS NUM_FACTURE, a.DateFacture AS DATEREQ, COUNT(*) AS nb, ROUND(SUM(a.MontantFacture), 2) AS SommeFacture, '' AS DatePaiement, '' AS NumTitre, '' AS NumPiece
                FROM edi.Annonce AS a
                WHERE a.Support = N'Bodacc' AND TRY_CONVERT(bigint, a.NumeroFacture) > 0 AND a.DateFacture BETWEEN {du} AND {au}
                  AND NOT EXISTS (SELECT 1 FROM edi.PaiementAnnonce AS p WHERE p.NumeroFactureBodacc = a.NumeroFacture)
                GROUP BY a.NumeroFacture, a.DateFacture, {Type} ORDER BY a.DateFacture, a.NumeroFacture, {Type}
                """,
        };
    }

    /// <summary>La même au texte de RIG v2 : l'édition posée le porte en paramètre, et son état Crystal le joue. Les dates écrites comme CD() (« 'aaaa-mm-jj hh:mm:ss' ») et CDInf() (« CONVERT(DATETIME,'aaaa-mm-jj 23:59:59',102) »).</summary>
    internal static string RequeteDeLEtat(Choix c)
    {
        var (du, au) = Bornes(c);
        return c.Option switch
        {
            Payees =>
                "select left(BDCCR_TYPE_BODACC,1) as TypeBod, BODPA_NUM_FACTURE as NUM_FACTURE, BDCCR_DATE_FACTURE as DATEREQ, count(*) as nb," +
                " round(BODPA_montant,2) as SommeFacture, BODPA_DATE_PAIEMENT as DatePaiement, BODPA_NUM_TITRE as NumTitre, BODPA_NUMERO_PIECE as NumPiece" +
                $" from bodacc right outer join bodacc_paiement on BDCCR_NUM_FACTURE = BODPA_NUM_FACTURE" +
                (c.ParPaiement ? $" Where BODPA_DATE_PAIEMENT >= {du} and BODPA_DATE_PAIEMENT <= {au}" : $" Where BDCCR_DATE_FACTURE >= {du} and BDCCR_DATE_FACTURE <= {au}") +
                " and BDCCR_NUM_FACTURE is not null" +
                " group by BODPA_NUM_FACTURE, BDCCR_DATE_FACTURE, left(BDCCR_TYPE_BODACC,1), BODPA_DATE_PAIEMENT, BODPA_NUM_TITRE, BODPA_NUMERO_PIECE, round(BODPA_montant,2)" +
                (c.ParPaiement ? " order by BODPA_DATE_PAIEMENT desc, BODPA_NUM_FACTURE, left(BDCCR_TYPE_BODACC,1)" : " order by BDCCR_DATE_FACTURE desc, BODPA_NUM_FACTURE, left(BDCCR_TYPE_BODACC,1)"),
            NonFacturees =>
                "select left(BDCCR_TYPE_BODACC,1) as TypeBod, BDCCR_NUM_FACTURE as NUM_FACTURE, BDCCR_DATE_ENVOI as DATEREQ, count(*) as nb, round(sum(BDCCR_COUT_BODACC),2) as SommeFacture," +
                " '' as DatePaiement, '' as NumTitre, '' as NumPiece" +
                $" from bodacc Where BDCCR_NUM_FACTURE Is Null and BDCCR_DATE_ENVOI >= {du} and BDCCR_DATE_ENVOI <= {au}" +
                " group by BDCCR_NUM_FACTURE, left(BDCCR_TYPE_BODACC,1), BDCCR_DATE_ENVOI order by BDCCR_DATE_ENVOI, left(BDCCR_TYPE_BODACC,1)",
            _ =>
                "select left(BDCCR_TYPE_BODACC,1) as TypeBod, BDCCR_NUM_FACTURE as NUM_FACTURE, BDCCR_DATE_FACTURE as DATEREQ, count(*) as nb, round(sum(BDCCR_montant_facture),2) as SommeFacture," +
                " '' as DatePaiement, '' as NumTitre, '' as NumPiece" +
                $" from bodacc left outer join bodacc_paiement on BDCCR_NUM_FACTURE = BODPA_NUM_FACTURE" +
                $" Where BODPA_NUM_FACTURE Is Null And BDCCR_NUM_FACTURE Is Not Null and BDCCR_NUM_FACTURE > 0" +
                $" and BDCCR_DATE_FACTURE >= {du} and BDCCR_DATE_FACTURE <= {au}" +
                " group by BDCCR_NUM_FACTURE, BDCCR_DATE_FACTURE, left(BDCCR_TYPE_BODACC,1) order by BDCCR_DATE_FACTURE, BDCCR_NUM_FACTURE, left(BDCCR_TYPE_BODACC,1)",
        };
    }

    /// <summary>L'identifiant d'une ligne : l'option (F à payer, P payée, N non facturée), le numéro de facture (ou le jour d'envoi) et le type.</summary>
    internal static string Id(string option, string facture, DateTime? date, string type) =>
        $"{(option == APayer ? "F" : option == Payees ? "P" : "N")}|{(option == NonFacturees ? date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : facture)}|{type}";

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var c = Lire(recherche, aujourdhui);
        var lignes = new List<LigneLue>();
        var total = 0;
        var texte = recherche.Critere(CritereFacture) ?? recherche.Texte?.Trim();
        await using var r = await LectureV2.LireAsync(baseGreffe, Requete(c), ct);
        while (await r.ReadAsync(ct))
        {
            var somme = Convert.ToDecimal(r["SommeFacture"] is DBNull ? 0m : r["SommeFacture"], CultureInfo.InvariantCulture);
            if (somme <= 0m) continue;   // CmdCharger_Click :47
            var facture = FormeLigne.Texte(r, "NUM_FACTURE");
            if (!string.IsNullOrEmpty(texte) && !facture.Contains(texte, StringComparison.OrdinalIgnoreCase)) continue;
            total++;
            if (lignes.Count >= plafond) continue;
            lignes.Add(Ligne(c.Option, r, facture, somme));
        }
        return new LignesLues(lignes, total);
    }

    private static LigneLue Ligne(string option, SqlDataReader r, string facture, decimal somme)
    {
        var type = FormeLigne.Texte(r, "TypeBod");
        var date = r["DATEREQ"] is DateTime d ? d : (DateTime?)null;
        var nb = Convert.ToInt32(r["nb"], CultureInfo.InvariantCulture);
        var groupe = type is "A" or "B" or "C" or "P" ? $"BODACC {type}" : "Autres annonces";
        var annonces = $"{nb} annonce{(nb > 1 ? "s" : "")}";
        return option switch
        {
            NonFacturees => new LigneLue($"Envois BODACC du {FormeLigne.Date(date)} · {groupe}", FormeLigne.Joindre(annonces, CriteresConsultation.Euros(somme), "non facturées"),
                groupe, "AFaire", []) { Id = Id(option, facture, date, type) },
            Payees => new LigneLue($"Facture BODACC {facture} · {groupe}",
                FormeLigne.Joindre($"du {FormeLigne.Date(date)}", annonces, CriteresConsultation.Euros(somme),
                    $"payée le {FormeLigne.Date(r["DatePaiement"] as DateTime?)}{(FormeLigne.Texte(r, "NumTitre") is { Length: > 0 } t ? $" (chèque {t})" : "")}"),
                groupe, "Validee", []) { Id = Id(option, facture, date, type) },
            _ => new LigneLue($"Facture BODACC {facture} · {groupe}", FormeLigne.Joindre($"du {FormeLigne.Date(date)}", annonces, CriteresConsultation.Euros(somme), "à payer"),
                groupe, "EnCours", []) { Id = Id(option, facture, date, type) },
        };
    }
}

/// <summary>« Relevé BODACC » (PROC_RELVEBOD) : les annonces du trimestre, gratuites et payantes (voir l'en-tête).</summary>
internal sealed class LecteurReleveBodacc : IRechercheEcran
{
    public string Procedure => "PROC_RELVEBOD";

    internal const string CritereTrimestre = "Trimestre", CritereAnnee = "Année";
    internal static readonly string[] Trimestres = ["1er", "2ème", "3ème", "4ème"];

    public IReadOnlyCollection<string> Criteres { get; } = [CritereTrimestre, CritereAnnee];

    /// <summary>Le trimestre et l'année (« 1er » de l'année en cours par défaut, Form_Load :593-606) ; null si la saisie n'en est pas un.</summary>
    internal static (string Trimestre, int Annee, DateTime Debut, DateTime Fin)? Periode(RechercheEcran r, DateTime aujourdhui)
    {
        var trimestre = r.Critere(CritereTrimestre) ?? "1er";
        var rang = Array.FindIndex(Trimestres, t => t.Equals(trimestre, StringComparison.OrdinalIgnoreCase));
        if (rang < 0) return null;
        var annee = aujourdhui.Year;
        if (r.Critere(CritereAnnee) is { } a && !int.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out annee)) return null;
        var debut = new DateTime(annee, 1 + 3 * rang, 1);
        return (Trimestres[rang], annee, debut, debut.AddMonths(3).AddDays(-1));
    }

    /// <summary>Les comptes de m_RenvoieBodacc (:637-662), en une requête : pour chaque type (A, B, C, P), gratuit ou non, rectificatif ou non,
    /// reversé ou non. BDCCR_TYPE_BODACC LIKE 'X%' : la première lettre.</summary>
    internal const string Comptes = """
        SELECT UPPER(LEFT(TypeAnnonce, 1)) AS Typ, CASE WHEN Cout = 0 THEN 1 ELSE 0 END AS Gratuit,
               CASE WHEN NatureAnnonce <> 'C' THEN 1 ELSE 0 END AS Rectif, CASE WHEN ControleQualite IS NOT NULL THEN 1 ELSE 0 END AS NonRev, COUNT(*) AS Nb
        FROM edi.Annonce WHERE Support = N'Bodacc' AND DatePublication >= @debut AND DatePublication <= @finSoir
          AND LEFT(TypeAnnonce, 1) IN ('A', 'B', 'C', 'P') AND Cout IS NOT NULL AND NatureAnnonce IS NOT NULL
        GROUP BY UPPER(LEFT(TypeAnnonce, 1)), CASE WHEN Cout = 0 THEN 1 ELSE 0 END, CASE WHEN NatureAnnonce <> 'C' THEN 1 ELSE 0 END,
                 CASE WHEN ControleQualite IS NOT NULL THEN 1 ELSE 0 END
        """;

    /// <summary>Une ligne du relevé (« G » ou « P ») : NOMBRE (initiales reversées), RECTIF (rectificatives reversées) et NONREV (initiales non
    /// reversées) par type, comme les colonnes de ##RELEVEBODACC (cmdImprimer_Click :63-90).</summary>
    internal sealed record LigneReleve(bool Gratuites, IReadOnlyDictionary<string, int> Nombre, IReadOnlyDictionary<string, int> Rectif, IReadOnlyDictionary<string, int> NonRev);

    internal static async Task<LigneReleve[]> LignesAsync(SqlDataReader r, CancellationToken ct)
    {
        var comptes = new Dictionary<(string Type, bool Gratuit, bool Rectif, bool NonRev), int>();
        while (await r.ReadAsync(ct))
            comptes[(r.GetString(0), r.GetInt32(1) == 1, r.GetInt32(2) == 1, r.GetInt32(3) == 1)] = r.GetInt32(4);
        int N(string t, bool g, bool rect, bool nonRev) => comptes.TryGetValue((t, g, rect, nonRev), out var n) ? n : 0;
        string[] types = ["A", "B", "C", "P"];
        return [.. new[] { true, false }.Select(g => new LigneReleve(g,
            types.ToDictionary(t => t, t => N(t, g, false, false)), types.ToDictionary(t => t, t => N(t, g, true, false)), types.ToDictionary(t => t, t => N(t, g, false, true))))];
    }

    // RIG v2 ouvre cet écran sans liste (FrmReleveBodacc.frm : le trimestre, l'année, les prix et « Imprimer ») : la liste vient des critères (ChercherAsync).
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (Periode(recherche, aujourdhui) is not { } p) return new LignesLues([], 0);
        LigneReleve[] lignes;
        await using (var r = await LectureV2.LireAsync(baseGreffe, Comptes, ct, new SqlParameter("@debut", p.Debut), new SqlParameter("@finSoir", p.Fin.AddHours(23).AddMinutes(59).AddSeconds(59))))
            lignes = await LignesAsync(r, ct);
        var titre = $"{p.Trimestre} trimestre {p.Annee}";
        return new LignesLues([.. lignes.Take(plafond).Select(l =>
        {
            var annonces = l.Nombre.Values.Sum() + l.Rectif.Values.Sum() + l.NonRev.Values.Sum();
            var nom = l.Gratuites ? "Gratuites" : "Payantes";
            return new LigneLue($"Annonces {nom.ToLowerInvariant()}", FormeLigne.Joindre(titre, $"{annonces} annonce{(annonces > 1 ? "s" : "")}"), nom,
                annonces == 0 ? "AFaire" : l.Rectif.Values.Sum() == 0 ? "EnCours" : "Validee", [])
            {
                Id = $"{(l.Gratuites ? "G" : "P")}|{p.Debut:yyyy-MM-dd}",
                Valeurs = [nom, .. new[] { "A", "B", "C", "P" }.SelectMany(t => new[] { l.Nombre[t].ToString(CultureInfo.InvariantCulture), l.Rectif[t].ToString(CultureInfo.InvariantCulture) }),
                           l.NonRev.Values.Sum().ToString(CultureInfo.InvariantCulture)],
            };
        })], lignes.Length);
    }
}

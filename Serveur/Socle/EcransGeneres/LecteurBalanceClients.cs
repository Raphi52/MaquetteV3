using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LA BALANCE DES CLIENTS (PROC_CLIBALANCE, lot 21 « Expresso 2/6 », 04/12/2026). Menu VB6 : CLIBALANCE (et CLIBALANCEW, compte WEB).
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmBalanceClients.frm :
//   - cmdImprimer_Click (:280-770) : les factures de la période par client (ARTICLE_UTILISE joint à FACTURE, :324-330), les provisions
//     (VENTILATION joint à ENCAISSEMENT, :364-377, sans PV si la case est décochée), la fusion par abrégé (:390-470) ;
//   - la phase 2 (:486-546) : les clients de la population sans mouvement, au solde précédent, sans les sommeil (sauf modifiés après
//     le début) ; les divers n'en ont pas (:489) ;
//   - les soldes précédents (ChargerSoldes :782-867, RecupSoldeUnitaire :867, CalculeSolde :895) : pour un compte standard, WEB ou greffe,
//     le dernier solde CLIENT_SOLDE daté jusqu'au jour de début, plus les mouvements entre ce solde et le début ; pour un compte PC ou
//     divers, les seuls mouvements avant le début (les soldes ne sont pas lus) ;
//   - les filtres (:629-668) : non soldées uniquement ; non soldées ou soldées durant la période (mouvements des articles, ARTUT_DATE_CREATION,
//     et des ventilations, inclusifs) ; le compte d'attente 99999999 (exclu sauf case, :333 et :369) ; les sommeil (:503-505).
// BORNES DE DATES (modOutilSQL.bas) : CDSup = début du jour (00:00:00), CDInf = 23:59:59 du jour.
// LA LISTE EST CALCULEE PAR UNE SEULE REQUETE SQL (Interne) : le lecteur et l'état posé dans la file des éditions (EcrivainBalanceClients.cs)
// lisent LA MEME requête, avec les dates écrites en dur (REQUETE de l'état relit exactement les lignes). Aucune requête ne commence par WITH
// (LectureV2 n'admet qu'un SELECT).
// Les critères sont les paramètres de l'état (Pont/EcransGeneres/ExpressoClients.cs). Les cases VB6 cochées par défaut (PV inclus, non
// soldées uniquement) sont des listes : une case absente vaut « non » (CriteresConsultation), donc le défaut VB6 se porte par la liste.
// Les cases chkArtWEB et chkOnlyClientsWEB de la fenêtre ne sont lues par aucun calcul de frmBalanceClients : non reprises.
// ETAT : la liste ne se calcule qu'avec la recherche (Rien n'est lu à l'ouverture, comme le relevé : « Rien n'est calculé avant Rechercher »).
// AJOUT V3 (non VB6) : la recherche par texte filtre l'affichage sur l'abrégé du client.
// ============================================================

/// <summary>Les critères de la balance, tels que la fenêtre VB6 les pose (valeurs par défaut comprises).</summary>
internal sealed record CriteresBalance(DateTime Debut, DateTime Fin, string Population, bool CompteAttente, bool PvInclus, bool EnSommeilInclus, string Soldes)
{
    // Les libellés des options : ceux du descripteur (Pont/EcransGeneres/ExpressoClients.cs), au mot près.
    internal const string Periode = "Période", PopulationLibelle = "Population", CompteAttenteLibelle = "Compte d'attente inclus",
                          PvLibelle = "Encaissements PV", SommeilLibelle = "En sommeil inclus", SoldesLibelle = "Soldes";
    internal const string Standard = "Comptes standard", Pc = "Comptes PC", Web = "Comptes WEB", Greffes = "Comptes greffes", Divers = "Clients divers";
    internal const string ChoixPvInclus = "PV inclus", ChoixPvExclus = "PV exclus";
    internal const string NonSoldees = "Non soldées uniquement", NonSoldeesPeriode = "Non soldées ou soldées durant la période", TousLesSoldes = "Tous les soldes";

    /// <summary>Le message de la fenêtre VB6 quand la fin précède le début (cmdImprimer_Click :305-309).</summary>
    internal const string PeriodeInverse = "La date de fin ne peut pas être inférieure à la date de début.";

    /// <summary>Les libellés des cinq populations : un groupe par population, et le titre de l'état (frmBalanceClients.frm:712-727).</summary>
    internal static readonly string[] Populations = [Standard, Pc, Web, Greffes, Divers];

    /// <summary>Le titre de l'état, comme la fenêtre VB6 le nomme selon l'option cochée (LancerEditionCrystal).</summary>
    internal string Titre => Population switch
    {
        Pc => "Balance des comptes PC",
        Web => "Balance des comptes WEB",
        Greffes => "Balance des clients Greffes",
        Divers => "Balance des clients divers",
        _ => "Balance des clients en compte",
    } + " du " + Debut.ToString("dd MMMM yyyy", FrancaisLong) + " au " + Fin.ToString("dd MMMM yyyy", FrancaisLong);

    private static readonly CultureInfo FrancaisLong = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Les solde précédent se lit dans CLIENT_SOLDE pour un compte standard, WEB ou greffe (ChargerSoldes :782-867) ; un compte PC ou
    /// divers le recalcule seul (CalculeSolde).</summary>
    internal bool SoldeLu => Population is Standard or Web or Greffes;

    /// <summary>Les clients divers n'ont pas de phase 2 (frmBalanceClients.frm:489).</summary>
    internal bool AvecSansMouvement => Population != Divers;

    /// <summary>Les critères lus d'une valeur par libellé (la recherche de l'état, ou les paramètres d'un geste). Une valeur absente prend le
    /// défaut de la fenêtre VB6 : la période de l'année en cours jusqu'à aujourd'hui (Form_Load :986-992), le premier choix de chaque liste.
    /// Null : la période ne se lit pas, ou la fin précède le début (le motif dit quoi corriger).</summary>
    internal static (CriteresBalance? Criteres, string? Motif, string? Champ) Lire(Func<string, string?> valeur, DateTime aujourdhui)
    {
        var (debut, fin) = (aujourdhui.Date.AddDays(1 - aujourdhui.DayOfYear), aujourdhui.Date);
        var periode = (valeur(Periode) ?? "").Split('|');
        if (periode.Length == 2 && periode[0].Trim().Length > 0)
        {
            if (CriteresConsultation.Date(periode[0]) is not { } d) return (null, "La date de début n'est pas une date.", Periode);
            debut = d;
        }
        if (periode.Length == 2 && periode[1].Trim().Length > 0)
        {
            if (CriteresConsultation.Date(periode[1]) is not { } f) return (null, "La date de fin n'est pas une date.", Periode);
            fin = f;
        }
        if (fin < debut) return (null, PeriodeInverse, Periode);

        var population = valeur(PopulationLibelle) is { Length: > 0 } p && Populations.Contains(p) ? p : Standard;
        var soldes = valeur(SoldesLibelle) is { Length: > 0 } s && s is NonSoldees or NonSoldeesPeriode or TousLesSoldes ? s : NonSoldees;
        var pv = valeur(PvLibelle) != ChoixPvExclus;
        return (new CriteresBalance(debut, fin, population, CriteresConsultation.OuiNon(valeur(CompteAttenteLibelle)) == true,
                pv, CriteresConsultation.OuiNon(valeur(SommeilLibelle)) == true, soldes), null, null);
    }

    /// <summary>Le jour de début à 00:00:00 (CDSup), puis à 23:59:59 (CDInf) ; la fin à 23:59:59.</summary>
    internal string Lit(DateTime d) => $"CONVERT(DATETIME, '{d:yyyy-MM-dd'T'HH:mm:ss}', 126)";
}

/// <summary>La requête de la balance : une seule requête SELECT, lue par le lecteur et reprise telle quelle par l'état.</summary>
internal static class BalanceClients
{
    /// <summary>La requête des lignes (sans tri ni plafond) : les dates écrites en dur, les critères en clauses fixes.</summary>
    internal static string Interne(CriteresBalance c)
    {
        var d0 = c.Lit(c.Debut.Date);
        var d1 = c.Lit(c.Debut.Date.AddHours(23).AddMinutes(59).AddSeconds(59));
        var f1 = c.Lit(c.Fin.Date.AddHours(23).AddMinutes(59).AddSeconds(59));
        var soldeLu = c.SoldeLu;
        var prec = soldeLu
            ? "ISNULL(ls.Montant, 0) + (ISNULL(va.M, 0) - ISNULL(vb.M, 0)) - (ISNULL(fa.M, 0) - ISNULL(fb.M, 0))"
            : "ISNULL(va.M, 0) - ISNULL(fa.M, 0)";
        var pv = c.PvInclus ? "" : "AND e.ENCMT_MODE_PAIEMENT <> 'PV'";
        // Phase 1 : un client avec un mouvement de la période (article d'une facture, ou encaissement ventilé) ; phase 2 : sans mouvement.
        var phase2 = c.AvecSansMouvement
            ? "c.NumeroCompte <> '99999999'" + (c.EnSommeilInclus ? "" : $" AND (c.Statut <> 'S' OR (c.Statut = 'S' AND c.DateDerniereModification > {d0}))")
            : "1 = 0";
        var attente = c.CompteAttente ? "1 = 1" : "c.NumeroCompte <> '99999999'";
        var filtre = c.Soldes switch
        {
            CriteresBalance.NonSoldees => "(x.Prec + x.Prov - x.Ttc) <> 0",
            CriteresBalance.NonSoldeesPeriode => $"""
                ((x.Prec + x.Prov - x.Ttc) <> 0 OR EXISTS (SELECT 1 FROM v2.ARTICLE_UTILISE AS ma WHERE ma.ARTUT_ID_CLIEN = x.Id
                    AND ma.ARTUT_DATE_CREATION >= {d0} AND ma.ARTUT_DATE_CREATION <= {f1})
                 OR EXISTS (SELECT 1 FROM v2.VENTILATION AS mv WHERE mv.VENTI_ID_CLIEN = x.Id
                    AND mv.VENTI_DATE_VENTILATION >= {d0} AND mv.VENTI_DATE_VENTILATION <= {f1}))
                """,
            _ => "1 = 1",
        };
        // Le dernier solde jusqu'au jour de début (CLISO_DATE_SOLDE <= CDInf(debut)), avec son jour (CONVERT(DATE)) : LS.
        var ls = $"""
            SELECT z.CLISO_ID_CLIEN AS IdClient, z.CLISO_MONTANT AS Montant, CONVERT(DATETIME, CONVERT(DATE, z.CLISO_DATE_SOLDE)) AS Jour
            FROM (SELECT s.CLISO_ID_CLIEN, s.CLISO_MONTANT, s.CLISO_DATE_SOLDE,
                         ROW_NUMBER() OVER (PARTITION BY s.CLISO_ID_CLIEN ORDER BY s.CLISO_DATE_SOLDE DESC, s.CLISO_ID_CLISO DESC) AS rn
                  FROM v2.CLIENT_SOLDE AS s WHERE s.CLISO_DATE_SOLDE <= {d1}) AS z
            WHERE z.rn = 1
            """;
        var joinsSolde = soldeLu
            ? $"""
              LEFT JOIN ({ls}) AS ls ON ls.IdClient = c.Id
              LEFT JOIN (SELECT l.IdClient, SUM(v.VENTI_MONTANT) AS M FROM ({ls}) AS l
                         INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_CLIEN = l.IdClient AND v.VENTI_DATE_VENTILATION < l.Jour
                         GROUP BY l.IdClient) AS vb ON vb.IdClient = c.Id
              LEFT JOIN (SELECT l.IdClient, SUM(f.FACTU_MONTANT_TTC) AS M FROM ({ls}) AS l
                         INNER JOIN v2.FACTURE AS f ON f.FACTU_ID_CLIEN = l.IdClient AND f.FACTU_DATE_CREATION < l.Jour
                         GROUP BY l.IdClient) AS fb ON fb.IdClient = c.Id
              """
            : "";
        return $"""
            SELECT x.Id, x.Abrege, x.Ht, x.Inpi, x.Bodacc, x.Autres, x.Tva, x.Ttc, x.Prov, x.Prec, x.Prec + x.Prov - x.Ttc AS Final
            FROM (
                SELECT c.Id, UPPER(c.Abrege) AS Abrege,
                       ISNULL(m.Ht, 0) AS Ht, ISNULL(m.Inpi, 0) AS Inpi, ISNULL(m.Bodacc, 0) AS Bodacc, ISNULL(m.Autres, 0) AS Autres,
                       CASE WHEN m.IdClient IS NULL THEN 0 ELSE ISNULL(t.Tva, 0) END AS Tva,
                       CASE WHEN m.IdClient IS NULL THEN 0 ELSE ISNULL(t.Ttc, 0) END AS Ttc,
                       ISNULL(p.Prov, 0) AS Prov,
                       {prec} AS Prec
                FROM rec.Client AS c
                LEFT JOIN (SELECT a.ARTUT_ID_CLIEN AS IdClient, SUM(a.ARTUT_PRIX_UHT * a.ARTUT_QUANTITE) AS Ht, SUM(a.ARTUT_MONTANT_INPI) AS Inpi,
                                  SUM(a.ARTUT_MONTANT_BODACC) AS Bodacc, SUM(a.ARTUT_MONTANT_AUTRE) AS Autres
                           FROM v2.ARTICLE_UTILISE AS a INNER JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = a.ARTUT_NUMERO_FACTURE
                           WHERE f.FACTU_DATE_CREATION >= {d0} AND f.FACTU_DATE_CREATION < {f1}
                           GROUP BY a.ARTUT_ID_CLIEN) AS m ON m.IdClient = c.Id
                LEFT JOIN (SELECT f.FACTU_ID_CLIEN AS IdClient, SUM(ISNULL(f.FACTU_MONTANT_TVA, 0)) AS Tva, SUM(ISNULL(f.FACTU_MONTANT_TTC, 0)) AS Ttc
                           FROM v2.FACTURE AS f WHERE f.FACTU_DATE_CREATION >= {d0} AND f.FACTU_DATE_CREATION < {f1}
                           GROUP BY f.FACTU_ID_CLIEN) AS t ON t.IdClient = c.Id
                LEFT JOIN (SELECT v.VENTI_ID_CLIEN AS IdClient, SUM(v.VENTI_MONTANT) AS Prov
                           FROM v2.VENTILATION AS v INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
                           WHERE v.VENTI_DATE_VENTILATION >= {d0} AND v.VENTI_DATE_VENTILATION < {f1} {pv}
                           GROUP BY v.VENTI_ID_CLIEN) AS p ON p.IdClient = c.Id
                LEFT JOIN (SELECT v.VENTI_ID_CLIEN AS IdClient, SUM(v.VENTI_MONTANT) AS M FROM v2.VENTILATION AS v
                           WHERE v.VENTI_DATE_VENTILATION < {d0} GROUP BY v.VENTI_ID_CLIEN) AS va ON va.IdClient = c.Id
                LEFT JOIN (SELECT f.FACTU_ID_CLIEN AS IdClient, SUM(f.FACTU_MONTANT_TTC) AS M FROM v2.FACTURE AS f
                           WHERE f.FACTU_DATE_CREATION < {d0} GROUP BY f.FACTU_ID_CLIEN) AS fa ON fa.IdClient = c.Id
                {joinsSolde}
                WHERE {PopulationSql(c)} AND ISNULL(c.Groupe, '') <> 'IN' AND {attente}
                  AND ((m.IdClient IS NOT NULL OR p.IdClient IS NOT NULL)
                       OR (m.IdClient IS NULL AND p.IdClient IS NULL AND {phase2}))
            ) AS x
            WHERE {filtre}
            """;
    }

    /// <summary>La population de frmBalanceClients.frm (ChargeList :842-930 et cmdImprimer) : type, compte PC ou WEB, greffe.</summary>
    internal static string PopulationSql(CriteresBalance c) => c.Population switch
    {
        CriteresBalance.Standard => "c.Type = 'C' AND c.EstComptePc = 0 AND c.EstCompteWeb = 0 AND " + HorsGreffe,
        CriteresBalance.Pc => "c.Type = 'C' AND c.EstComptePc = 1 AND " + HorsGreffe,
        CriteresBalance.Web => "c.Type = 'C' AND c.EstCompteWeb = 1 AND " + HorsGreffe,
        CriteresBalance.Greffes => "c.Type = 'C' AND c.EstComptePc = 0 AND c.EstCompteWeb = 0 AND c.Groupe = 'GR' AND c.CodeGreffe IS NOT NULL",
        _ => "c.Type <> 'C' AND c.EstComptePc = 0 AND c.EstCompteWeb = 0 AND " + HorsGreffe,
    };

    private const string HorsGreffe = "(ISNULL(c.Groupe, '') <> 'GR' OR c.CodeGreffe IS NULL)";

    /// <summary>La requête de la liste, plafonnée et numérotée (le total de la requête, COUNT(*) OVER ()) : le lecteur.</summary>
    internal static string Liste(CriteresBalance c, bool avecTexte) => $"""
        SELECT TOP (@plafond) q.*, COUNT(*) OVER () AS Total
        FROM ({Interne(c)}) AS q
        WHERE {(avecTexte ? "(@texte IS NULL OR q.Abrege LIKE @texte)" : "1 = 1")}
        ORDER BY q.Abrege, q.Id
        """;

    /// <summary>La requête que l'état relit (REQUETE, EditionsEtatsV2.Etat) : les lignes retenues (<paramref name="filtre"/>), sans plafond, dans l'ordre de la fenêtre VB6.</summary>
    internal static string Etat(CriteresBalance c, string filtre) => $"SELECT q.* FROM ({Interne(c)}) AS q WHERE {filtre} ORDER BY q.Abrege, q.Id";

    /// <summary>Les lignes que « Visualiser » pose : celles qui sont à l'écran (le geste porte leurs identifiants, FormeEtat.tsx « agir »),
    /// toutes celles des critères sans identifiant (un appel direct).</summary>
    internal static string Retenues(IReadOnlyCollection<int> ids) => ids.Count > 0 ? $"q.Id IN ({string.Join(",", ids)})" : "1 = 1";
}

/// <summary>Le lecteur de la balance (PROC_CLIBALANCE) : rien à l'ouverture, la liste à la recherche avec ses critères.</summary>
internal sealed class LecteurBalanceClients : IRechercheEcran
{
    public string Procedure => "PROC_CLIBALANCE";

    /// <summary>Les critères du descripteur (Pont/EcransGeneres/ExpressoClients.cs) : ceux que la recherche reçoit.</summary>
    public IReadOnlyCollection<string> Criteres { get; } =
        [CriteresBalance.Periode, CriteresBalance.PopulationLibelle, CriteresBalance.CompteAttenteLibelle, CriteresBalance.PvLibelle,
         CriteresBalance.SommeilLibelle, CriteresBalance.SoldesLibelle];

    /// <summary>frmBalanceClients : la balance ne se calcule qu'à la demande (Visualiser ou Rechercher) : rien à l'ouverture.</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (criteres, motif, _) = CriteresBalance.Lire(recherche.Critere, aujourdhui);
        if (criteres is null) return new LignesLues([], 0);
        var texte = string.IsNullOrWhiteSpace(recherche.Texte) ? null : FormeLigne.Contient(recherche.Texte);
        return await LectureEcran.LireAsync(baseGreffe, BalanceClients.Liste(criteres, texte is not null), Ligne(criteres), ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@texte", (object?)texte ?? DBNull.Value));
    }

    /// <summary>Une ligne de la balance : client, colonnes VB6 (prix HT, BODACC, INPI, autres, TVA, TTC, provision, débit et crédit du
    /// mouvement, solde précédent, solde de fin débiteur et créditeur). État : débiteur à relancer, créditeur, soldé.</summary>
    internal static Func<SqlDataReader, LigneLue> Ligne(CriteresBalance c) => r =>
    {
        var ht = CriteresConsultation.Decimal(r, "Ht") ?? 0m;
        var inpi = CriteresConsultation.Decimal(r, "Inpi") ?? 0m;
        var bodacc = CriteresConsultation.Decimal(r, "Bodacc") ?? 0m;
        var autres = CriteresConsultation.Decimal(r, "Autres") ?? 0m;
        var tva = CriteresConsultation.Decimal(r, "Tva") ?? 0m;
        var ttc = CriteresConsultation.Decimal(r, "Ttc") ?? 0m;
        var prov = CriteresConsultation.Decimal(r, "Prov") ?? 0m;
        var prec = CriteresConsultation.Decimal(r, "Prec") ?? 0m;
        var fin = prec + prov - ttc;
        var (debit, credit) = Mouvement(ttc, prov);
        var (finDebit, finCredit) = Fin(fin);
        var abrege = FormeLigne.Texte(r, "Abrege");
        var etat = fin < 0 ? "AFaire" : fin > 0 ? "EnCours" : "Validee";
        var precisions = FormeLigne.Joindre(
            fin < 0 ? $"débiteur {CriteresConsultation.Euros(finDebit)}" : fin > 0 ? $"créditeur {CriteresConsultation.Euros(finCredit)}" : "soldé",
            $"TTC {CriteresConsultation.Euros(ttc)}", prov != 0 ? $"provision {CriteresConsultation.Euros(prov)}" : "");
        return new LigneLue(abrege, precisions, c.Population, etat, [])
        {
            Id = FormeLigne.Texte(r, "Id"),
            Valeurs = [abrege, Montant(ht), Montant(bodacc), Montant(inpi), Montant(autres), Montant(tva), Montant(ttc), Montant(prov),
                       Montant(debit), Montant(credit), Montant(prec), Montant(finDebit), Montant(finCredit)],
        };
    };

    /// <summary>Le débit et le crédit du mouvement de la période (frmBalanceClients.frm, Insere_Article et phase 1) : TTC - provision.</summary>
    internal static (decimal Debit, decimal Credit) Mouvement(decimal ttc, decimal prov)
        => ttc > prov ? (ttc - prov, 0m) : (0m, prov - ttc);

    /// <summary>Le solde de fin : créditeur si positif, débiteur si négatif (frmBalanceClients.frm, Insere_Article :946-970).</summary>
    internal static (decimal Debit, decimal Credit) Fin(decimal fin) => fin < 0 ? (-fin, 0m) : (0m, fin);

    /// <summary>Un montant tel que la ligne le porte (point décimal, deux décimales), comme les autres lignes de l'état.</summary>
    internal static string Montant(decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);
}

using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « STATISTIQUES » DE L'EXPRESSO (PROC_STATS) : les lignes et « Imprimer » (lot 26 du plan-0b5d53ce, 11/12/2026 ; descripteur :
/// Pont/EcransGeneres/ExpressoExpertises.cs). Mode d'emploi : LecteurEcran.cs et EcrivainEcran.cs.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmStatistiques.frm, cmdImprimer_Click (:11-43 : « La date
/// de fin doit être supérieure à la date de début ») et ses six éditions, chacune une table de travail ##STAT_* (tempdb) relue par son état :
///   1. « Répartition des encaissements » (ImprimEncaissRepart :233-352) : par mode de paiement, le nombre, le total, la moyenne, le plus gros,
///      le plus petit encaissement de la période (ENCMT_DATE_ENCAISSEMENT >= début 00:00 et &lt; fin 23:59:59), leur part en nombre et en
///      montant ; triés par part décroissante ; Expresso_Stat_Encaiss.rpt ;
///   2. « Rapprochement des encaissements » (ImprimRappEncaiss :44-218) : les encaissements des clients divers (CLIEN_TYPE 'D') par mode ; pour
///      chaque client et affaire ventilés, le montant ventilé « consommé » (ConsommeMontant :219-231) par les autres, le BODACC, l'INPI puis
///      les émoluments de ses articles (ARTICLE_UTILISE) ; le reste aux émoluments ; un remboursement (RBT) en négatif ; Expresso_Stat_RappEncaiss.rpt ;
///   3. « Évolution des encaissements » (ImprimEncaissParJour :353-468) : le total par jour (moins de 3 mois : DateDiff("m") &lt; 3) ou par mois,
///      et celui du même jour (du même mois) de l'année précédente ; Expresso_Stat_EncParJour.rpt ;
///   4. « Répartition des ventes » (ImprimRepartVtes :629-758) : par type de client (« Compte » pour C, « Divers » sinon), le nombre d'articles
///      (ARTICLE_UTILISE créés dans la période), le HT, la TVA, le BODACC, l'INPI, les autres, le TTC (leur somme), la part en nombre ;
///      Expresso_STAT_VENTE.rpt ;
///   5. « Ventes par catégorie » (ImprimReparVtesCategorie2 :883-1036) : les articles des factures de la période, à la version d'article en
///      vigueur, par facture : la catégorie du premier article, celle d'un TITRE (TI) s'il y en a, le nombre (les titres s'il y en a, sinon les
///      quantités -- la V2 écrit « titres + quantités » pour toutes les factures sauf la dernière, :955-959, écart repris tel quel), regroupés par
///      catégorie (« * Non Affecté * ») ; option « Exclure les clients internes » (CLIEN_GROUPE &lt;&gt; 'IN') ; « Aucune donnée ne correspond aux
///      critères saisis. » ; Expresso_STAT_VENTE_CATEGORIE.rpt ;
///   6. « Évolution du CA » (ImprimVenteParJour :469-599) : le nombre et le TTC des factures par jour ou par mois, et l'année précédente ;
///      Expresso_Stat_VteParJour.rpt.
/// La V2 lit la base de l'Expresso (InitConnexion) : ici la base du greffe, ses tables v2.* ; le client : rec.Client (Type = CLIEN_TYPE, Groupe =
/// CLIEN_GROUPE). L'ÉTAT : sa requête (REQUETE de la file des éditions) relit EXACTEMENT les lignes de la table de travail de la V2, aux noms et dans
/// l'ordre de ses colonnes, écrites en constantes (la table ##STAT_* n'existe que le temps de l'édition).
/// LIGNES (règle écrite) : une ligne sans nombre ni montant -> AFaire ; les évolutions (comparées à l'année précédente) -> Validee ; les autres -> EnCours.
/// </summary>
internal static class StatistiquesExpresso
{
    internal const string CriterePeriode = "Période", CritereStatistique = "Statistique", CritereInternes = "Exclure les clients internes";

    internal static readonly string[] Noms =
    [
        "Répartition des encaissements", "Rapprochement des encaissements", "Évolution des encaissements", "Répartition des ventes",
        "Ventes par catégorie", "Évolution du CA",
    ];

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Une ligne de statistique : ses cellules à l'écran et la ligne de la table de travail de la V2 (colonne, valeur SQL).</summary>
    internal sealed record Ligne(string Libelle, int Nombre, decimal Montant, string[] Valeurs, (string Colonne, string Sql)[] Table, bool Comparee);

    internal sealed record Resultat(int Rang, string Titre, string Rpt, Ligne[] Lignes, string? SiVide);

    /// <summary>La période (du 1er du mois au jour par défaut) et la statistique (la première par défaut) ; null : une période inversée.</summary>
    internal static (DateTime Du, DateTime Au, int Rang, bool Internes)? Choix(RechercheEcran r, DateTime aujourdhui)
    {
        var bornes = (r.Critere(CriterePeriode) ?? "").Split('|');
        var du = (CriteresConsultation.Date(bornes[0]) ?? new DateTime(aujourdhui.Year, aujourdhui.Month, 1)).Date;
        var au = (CriteresConsultation.Date(bornes.Length > 1 ? bornes[1] : null) ?? aujourdhui).Date;
        if (du > au) return null;
        var nom = r.Critere(CritereStatistique);
        var rang = nom is null ? 0 : Array.FindIndex(Noms, n => n.Equals(nom, StringComparison.OrdinalIgnoreCase));
        return (du, au, Math.Max(rang, -1), Expertises.Coche(r.Critere(CritereInternes)));
    }

    private static string M(decimal d) => d.ToString("0.000", CultureInfo.InvariantCulture);
    private static string T(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";
    private static string F(decimal d) => CriteresConsultation.MontantFiche(Math.Round(d, 2));
    private static string P(decimal d) => d.ToString("0.0", Francais) + " %";

    private static async Task<List<object?[]>> LignesAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, string sql, params SqlParameter[] p)
    {
        var lues = new List<object?[]>();
        await using var r = await lire(sql, p);
        while (await r.ReadAsync())
        {
            var v = new object?[r.FieldCount];
            for (var i = 0; i < r.FieldCount; i++) v[i] = r.IsDBNull(i) ? null : r.GetValue(i);
            lues.Add(v);
        }
        return lues;
    }

    private static decimal D(object? o) => o is null ? 0m : Convert.ToDecimal(o, CultureInfo.InvariantCulture);
    private static int I(object? o) => o is null ? 0 : Convert.ToInt32(o, CultureInfo.InvariantCulture);

    /// <summary>La statistique <paramref name="rang"/> de la période, lue par <paramref name="lire"/> (la base du lecteur, ou la transaction du geste).</summary>
    internal static async Task<Resultat> CalculerAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, int rang, DateTime du, DateTime au, bool internes,
                                                       DateTime maintenant)
    {
        var periode = $"\ndu {du.ToString("dd MMMM yyyy", Francais)} au {au.ToString("dd MMMM yyyy", Francais)}";
        SqlParameter[] Bornes() => [new("@du", du), new("@auSoir", au.AddHours(23).AddMinutes(59).AddSeconds(59))];
        var parMois = (au.Year - du.Year) * 12 + au.Month - du.Month >= 3;   // DateDiff("m", DtpDebut, DtpFin) < 3 : par jour
        switch (rang)
        {
            case 1:
            {
                // ImprimRappEncaiss : les modes des clients divers, puis chaque client et affaire ventilés, et les montants de leurs articles.
                var modes = await LignesAsync(lire, """
                    SELECT e.ENCMT_MODE_PAIEMENT, mp.R_MODEPAIEME_TYPE FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT
                    INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN INNER JOIN v2.MODE_PAIEMENT AS mp ON e.ENCMT_MODE_PAIEMENT = mp.R_MODEPAIEME_VALEUR
                    WHERE e.ENCMT_DATE_ENCAISSEMENT >= @du AND e.ENCMT_DATE_ENCAISSEMENT < @auSoir AND c.Type = 'D'
                    GROUP BY e.ENCMT_MODE_PAIEMENT, mp.R_MODEPAIEME_TYPE ORDER BY e.ENCMT_MODE_PAIEMENT
                    """, Bornes());
                var details = await LignesAsync(lire, """
                    SELECT e.ENCMT_MODE_PAIEMENT, SUM(v.VENTI_MONTANT), ISNULL(a.Autres, 0), ISNULL(a.Bodacc, 0), ISNULL(a.Inpi, 0), ISNULL(a.Ttc, 0)
                    FROM v2.VENTILATION AS v INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN
                    OUTER APPLY (SELECT SUM(u.ARTUT_MONTANT_AUTRE) AS Autres, SUM(u.ARTUT_MONTANT_BODACC) AS Bodacc, SUM(u.ARTUT_MONTANT_INPI) AS Inpi, SUM(u.ARTUT_MONTANT_TTC) AS Ttc
                                 FROM v2.ARTICLE_UTILISE AS u WHERE u.ARTUT_ID_AFFRE = v.VENTI_ID_AFFRE AND u.ARTUT_ID_CLIEN = v.VENTI_ID_CLIEN) AS a
                    WHERE e.ENCMT_DATE_ENCAISSEMENT >= @du AND e.ENCMT_DATE_ENCAISSEMENT < @auSoir AND c.Type = 'D'
                    GROUP BY e.ENCMT_MODE_PAIEMENT, v.VENTI_ID_CLIEN, v.VENTI_ID_AFFRE, a.Autres, a.Bodacc, a.Inpi, a.Ttc
                    ORDER BY v.VENTI_ID_CLIEN, v.VENTI_ID_AFFRE
                    """, Bornes());
                var lignes = new List<Ligne>();
                foreach (var mode in modes)
                {
                    var code = (string)mode[0]!;
                    decimal autres = 0, bodacc = 0, inpi = 0, emol = 0;
                    foreach (var d in details.Where(x => (string)x[0]! == code))
                    {
                        var reste = D(d[1]);
                        void Consommer(decimal aConsommer, ref decimal cible)   // ConsommeMontant :219-231
                        {
                            if (reste == 0) return;
                            reste = Math.Abs(reste);
                            if (reste > aConsommer) { cible += aConsommer; reste -= aConsommer; }
                            else { cible += reste; reste = 0; }
                        }
                        var (a, b, n, t) = (D(d[2]), D(d[3]), D(d[4]), D(d[5]));
                        Consommer(a, ref autres);
                        Consommer(b, ref bodacc);
                        Consommer(n, ref inpi);
                        Consommer(t - a - b - n, ref emol);
                        if (reste > 0) emol += reste;
                    }
                    if ((mode[1] as string) == "RBT") (autres, bodacc, inpi, emol) = (-autres, -bodacc, -inpi, -emol);
                    var total = autres + bodacc + inpi + emol;
                    lignes.Add(new Ligne(code, 0, total, [code, "", F(total), "", "", "", "", $"autres {F(autres)} · BODACC {F(bodacc)} · INPI {F(inpi)} · émoluments {F(emol)}"],
                        [("MODE_PAIEMENT", T(code)), ("AUTRES", M(autres)), ("BODACC", M(bodacc)), ("INPI", M(inpi)), ("EMOL", M(emol))], false));
                }
                return new Resultat(1, "Statistiques des encaissements" + periode, "Expresso_Stat_RappEncaiss.rpt", [.. lignes], null);
            }
            case 2 or 5:
            {
                var encaissements = rang == 2;
                var (table, date, mesure) = encaissements ? ("v2.ENCAISSEMENT", "ENCMT_DATE_ENCAISSEMENT", "ENCMT_MONTANT") : ("v2.FACTURE", "FACTU_DATE_CREATION", "FACTU_MONTANT_TTC");
                var cle = parMois ? $"YEAR(p.{date}), MONTH(p.{date})" : $"CONVERT(date, p.{date})";
                var n1 = parMois
                    ? $"MONTH(q.{date}) = MONTH(MIN(p.{date})) AND YEAR(q.{date}) = YEAR(MIN(p.{date})) - 1"
                    : $"YEAR(q.{date}) = YEAR(MIN(p.{date})) - 1 AND MONTH(q.{date}) = MONTH(MIN(p.{date})) AND DAY(q.{date}) = DAY(MIN(p.{date}))";
                var lues = await LignesAsync(lire, $"""
                    SELECT MIN(p.{date}), COUNT(*), SUM(p.{mesure}),
                           (SELECT COUNT(*) FROM {table} AS q WHERE {n1}), (SELECT SUM(q.{mesure}) FROM {table} AS q WHERE {n1})
                    FROM {table} AS p WHERE p.{date} >= @du AND p.{date} <= @auSoir GROUP BY {cle} ORDER BY {cle}
                    """, Bornes());
                var lignes = lues.Select(l =>
                {
                    var jour = (DateTime)l[0]!;
                    var libelle = parMois ? new DateTime(jour.Year, jour.Month, 1).ToString("MMMM yyyy", Francais) : jour.ToString("dd/MM/yy", CultureInfo.InvariantCulture);
                    var amj = parMois ? libelle : jour.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture);
                    var (nb, total, nbN1, totalN1) = (I(l[1]), D(l[2]), I(l[3]), D(l[4]));
                    return encaissements
                        ? new Ligne(libelle, nb, total, [libelle, "", F(total), "", "", "", "", $"année précédente {F(totalN1)}"],
                            [("DATE_JMA", T(libelle)), ("DATE_AMJ", T(amj)), ("TOTAL", M(total)), ("TOTALN1", M(totalN1))], true)
                        : new Ligne(libelle, nb, total, [libelle, nb.ToString(CultureInfo.InvariantCulture), F(total), "", "", "", "", $"année précédente : {nbN1} factures, {F(totalN1)}"],
                            [("DATE_JMA", T(libelle)), ("DATE_AMJ", T(amj)), ("NBARTICLES", nb.ToString(CultureInfo.InvariantCulture)), ("MONTANT", M(total)),
                             ("NbArticlesN1", nbN1.ToString(CultureInfo.InvariantCulture)), ("MONTANTN1", M(totalN1))], true);
                }).ToArray();
                var titre = encaissements ? $"Evolution du volume des encaissements par {(parMois ? "mois" : "jour")}" : $"Evolution du CA par {(parMois ? "mois" : "jour")}";
                return new Resultat(rang, titre + periode, encaissements ? "Expresso_Stat_EncParJour.rpt" : "Expresso_Stat_VteParJour.rpt", lignes, null);
            }
            case 3:
            {
                var lues = await LignesAsync(lire, """
                    SELECT c.Type, COUNT(*), SUM(u.ARTUT_PRIX_UHT), SUM(u.ARTUT_PRIX_UHT * (u.ARTUT_TAUX_TVA / 100)), SUM(u.ARTUT_MONTANT_BODACC), SUM(u.ARTUT_MONTANT_INPI),
                           SUM(u.ARTUT_MONTANT_AUTRE)
                    FROM v2.ARTICLE_UTILISE AS u INNER JOIN rec.Client AS c ON c.Id = u.ARTUT_ID_CLIEN
                    WHERE u.ARTUT_DATE_CREATION >= @du AND u.ARTUT_DATE_CREATION < @auSoir GROUP BY c.Type ORDER BY c.Type
                    """, Bornes());
                int tous;
                await using (var r = await lire("SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_DATE_CREATION >= @du AND ARTUT_DATE_CREATION < @auSoir", Bornes()))
                    tous = await r.ReadAsync() ? r.GetInt32(0) : 0;
                var lignes = lues.Select(l =>
                {
                    var type = (l[0] as string) == "C" ? "Compte" : "Divers";
                    var (nb, ht, tva, bodacc, inpi, autres) = (I(l[1]), D(l[2]), D(l[3]), D(l[4]), D(l[5]), D(l[6]));
                    var ttc = ht + tva + bodacc + inpi + autres;
                    var part = tous == 0 ? 0m : nb * 100m / tous;
                    return new Ligne(type, nb, ttc, [type, nb.ToString(CultureInfo.InvariantCulture), F(ttc), "", "", "", P(part), $"HT {F(ht)} · TVA {F(tva)} · BODACC {F(bodacc)} · INPI {F(inpi)} · autres {F(autres)}"],
                        [("TYPE_CLIENT", T(type)), ("NOMBRE_ARTICLE", nb.ToString(CultureInfo.InvariantCulture)), ("MONTANT_HT", M(ht)), ("MONTANT_TVA", M(tva)), ("MONTANT_BODACC", M(bodacc)),
                         ("MONTANT_INPI", M(inpi)), ("MONTANT_AUTRES", M(autres)), ("MONTANT_TTC", M(ttc)), ("POURCENT", M(part))], false);
                }).OrderByDescending(l => l.Nombre).ToArray();   // ORDER BY POURCENT DESC
                return new Resultat(3, "Statistiques des ventes" + periode, "Expresso_STAT_VENTE.rpt", lignes, null);
            }
            case 4:
            {
                var lues = await LignesAsync(lire, $"""
                    SELECT u.ARTUT_PRIX_UHT * u.ARTUT_QUANTITE, u.ARTUT_PRIX_UHT * u.ARTUT_QUANTITE * (u.ARTUT_TAUX_TVA / 100), u.ARTUT_MONTANT_BODACC, u.ARTUT_MONTANT_INPI,
                           u.ARTUT_MONTANT_AUTRE, u.ARTUT_MONTANT_TTC, a.ARTCL_TYPE_ARTICLE, u.ARTUT_QUANTITE, u.ARTUT_NUMERO_FACTURE, k.ARTCA_LIBELLE, u.ARTUT_ID_ARTUT
                    FROM v2.ARTICLE_UTILISE AS u LEFT JOIN v2.ARTICLE AS a ON u.ARTUT_CODE_ARTICLE = a.ARTCL_CODE_ARTICLE_GREFFE
                    LEFT JOIN v2.ARTICLE_CATEGORIE AS k ON a.ARTCL_ID_ARTCA = k.ARTCA_ID_ARTCA
                    INNER JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = u.ARTUT_NUMERO_FACTURE
                    {(internes ? "INNER JOIN rec.Client AS c ON u.ARTUT_ID_CLIEN = c.Id" : "")}
                    WHERE f.FACTU_DATE_CREATION >= @du AND f.FACTU_DATE_CREATION <= @auSoir
                      AND (a.ARTCL_DATE_APPLICATION = (SELECT MAX(x.ARTCL_DATE_APPLICATION) FROM v2.ARTICLE AS x WHERE x.ARTCL_CODE_ARTICLE_GREFFE = a.ARTCL_CODE_ARTICLE_GREFFE
                                                       AND x.ARTCL_DATE_APPLICATION <= @maintenant) OR a.ARTCL_ID_ARTCL IS NULL)
                      {(internes ? "AND ISNULL(c.Groupe, '') <> 'IN'" : "")}
                    ORDER BY u.ARTUT_NUMERO_FACTURE, u.ARTUT_ID_ARTUT
                    """, [.. Bornes(), new SqlParameter("@maintenant", maintenant)]);
                // ImprimReparVtesCategorie2 :933-1000 : une ligne par facture dans ##STAT_VENTE_CAT, puis la somme par catégorie.
                var parFacture = new List<(string Categorie, decimal Emol, decimal Tva, decimal Bodacc, decimal Inpi, decimal Autres, decimal Ttc, int Nombre)>();
                if (lues.Count > 0)
                {
                    string facture = lues[0][8] as string ?? "", categorie = lues[0][9] as string ?? "";
                    decimal emol = 0, tva = 0, bodacc = 0, inpi = 0, autres = 0, ttc = 0;
                    int nb = 0, titres = 0;
                    object? precedent = null;
                    foreach (var l in lues)
                    {
                        if ((l[8] as string ?? "") != facture)
                        {
                            parFacture.Add((categorie.Trim().Length == 0 ? "* Non Affecté *" : categorie, emol, tva, bodacc, inpi, autres, ttc, titres + nb));
                            (facture, categorie, emol, tva, bodacc, inpi, autres, ttc, nb, titres) = (l[8] as string ?? "", l[9] as string ?? "", 0, 0, 0, 0, 0, 0, 0, 0);
                        }
                        if (!Equals(precedent, l[10]))
                        {
                            if ((l[6] as string) == "TI") { categorie = l[9] as string ?? ""; titres += I(l[7]); }
                            (emol, tva, bodacc, inpi, autres) = (emol + D(l[0]), tva + D(l[1]), bodacc + D(l[2]), inpi + D(l[3]), autres + D(l[4]));
                            ttc += Math.Round(D(l[5]), 2, MidpointRounding.ToEven);
                            nb += I(l[7]);
                            precedent = l[10];
                        }
                    }
                    parFacture.Add((categorie, emol, tva, bodacc, inpi, autres, ttc, titres > 0 ? titres : nb));   // la dernière : sans « * Non Affecté * » (:1006-1016)
                }
                var lignes = parFacture.GroupBy(x => x.Categorie).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
                {
                    var (emol, tva, bodacc, inpi, autres, ttc, nb) = (g.Sum(x => x.Emol), g.Sum(x => x.Tva), g.Sum(x => x.Bodacc), g.Sum(x => x.Inpi), g.Sum(x => x.Autres), g.Sum(x => x.Ttc), g.Sum(x => x.Nombre));
                    return new Ligne(g.Key, nb, ttc, [g.Key, nb.ToString(CultureInfo.InvariantCulture), F(ttc), "", "", "", "", $"émoluments {F(emol)} · TVA {F(tva)} · BODACC {F(bodacc)} · INPI {F(inpi)} · autres {F(autres)}"],
                        [("CATEGORIE", T(g.Key)), ("SumEmol", M(emol)), ("sumTVA", M(tva)), ("SumBodacc", M(bodacc)), ("suminpi", M(inpi)), ("SumAutres", M(autres)), ("SumTTC", M(ttc)),
                         ("SumNB", nb.ToString(CultureInfo.InvariantCulture))], false);
                }).ToArray();
                return new Resultat(4, "Statistiques des ventes par catégorie" + periode, "Expresso_STAT_VENTE_CATEGORIE.rpt", lignes,
                    "Aucune donnée ne correspond aux critères saisis. Veuillez modifier la période et réessayer.");
            }
            default:
            {
                var lues = await LignesAsync(lire, """
                    SELECT ENCMT_MODE_PAIEMENT, COUNT(*), SUM(ENCMT_MONTANT), AVG(ENCMT_MONTANT), MAX(ENCMT_MONTANT), MIN(ENCMT_MONTANT) FROM v2.ENCAISSEMENT
                    WHERE ENCMT_DATE_ENCAISSEMENT >= @du AND ENCMT_DATE_ENCAISSEMENT < @auSoir GROUP BY ENCMT_MODE_PAIEMENT ORDER BY ENCMT_MODE_PAIEMENT
                    """, Bornes());
                var tous = lues.Sum(l => I(l[1]));
                var montant = lues.Sum(l => D(l[2]));
                var lignes = lues.Select(l =>
                {
                    var (mode, nb, total, moyenne, gros, petit) = ((string)l[0]!, I(l[1]), D(l[2]), D(l[3]), D(l[4]), D(l[5]));
                    var (part, partMt) = (tous == 0 ? 0m : nb * 100m / tous, montant == 0 ? 0m : total * 100m / montant);
                    return new Ligne(mode, nb, total, [mode, nb.ToString(CultureInfo.InvariantCulture), F(total), F(moyenne), F(gros), F(petit), P(part), $"{P(partMt)} du montant"],
                        [("MODE_PAIEMENT", T(mode)), ("NOMBRE_ENCAISS", nb.ToString(CultureInfo.InvariantCulture)), ("MONTANT_TOTAL", M(total)), ("MOYENNE", M(moyenne)),
                         ("PLUSGROS", M(gros)), ("PLUSPETIT", M(petit)), ("POURCENT", M(part)), ("POURCENTMT", M(partMt))], false);
                }).OrderByDescending(l => l.Nombre).ToArray();   // ORDER BY POURCENT DESC
                return new Resultat(0, "Statistiques des encaissements" + periode, "Expresso_Stat_Encaiss.rpt", lignes, null);
            }
        }
    }

    /// <summary>La requête de l'état : les lignes de la table de travail, en constantes, dans l'ordre et aux colonnes du SELECT de la V2.</summary>
    internal static string Requete(Resultat r) => r.Lignes.Length == 0
        ? "SELECT NULL AS AUCUNE_LIGNE WHERE 1 = 0"
        : string.Join(" UNION ALL ", r.Lignes.Select((l, n) => "SELECT " + string.Join(", ", l.Table.Select(c => $"{c.Sql} AS {c.Colonne}")) + $", {n + 1} AS ID"))
          + " ORDER BY ID";

    internal static string Groupe(int rang) => rang < 3 ? "Encaissements" : "Ventes";
}

/// <summary>« Statistiques » (PROC_STATS) : les lignes de la statistique choisie (voir l'en-tête).</summary>
internal sealed class LecteurStatistiquesExpresso : IRechercheEcran
{
    public string Procedure => "PROC_STATS";

    public IReadOnlyCollection<string> Criteres { get; } = [StatistiquesExpresso.CriterePeriode, StatistiquesExpresso.CritereStatistique, StatistiquesExpresso.CritereInternes];

    // RIG v2 ouvre cet écran sans liste (frmStatistiques.frm : la période, une option et « Imprimer ») : la liste vient des critères (ChercherAsync).
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (StatistiquesExpresso.Choix(recherche, aujourdhui) is not { Rang: >= 0 } c) return new LignesLues([], 0);
        var r = await StatistiquesExpresso.CalculerAsync((sql, p) => LectureV2.LireAsync(baseGreffe, sql, ct, p), c.Rang, c.Du, c.Au, c.Internes, aujourdhui);
        return new LignesLues([.. r.Lignes.Take(plafond).Select((l, n) => new LigneLue(l.Libelle,
            FormeLigne.Joindre(StatistiquesExpresso.Noms[r.Rang], l.Nombre > 0 ? $"{l.Nombre}" : null, CriteresConsultation.Euros(l.Montant)),
            StatistiquesExpresso.Groupe(r.Rang), l.Nombre == 0 && l.Montant == 0 ? "AFaire" : l.Comparee ? "Validee" : "EnCours", [])
            { Id = $"{r.Rang}|{n + 1}", Valeurs = l.Valeurs })], r.Lignes.Length);
    }
}

/// <summary>« Statistiques » (PROC_STATS) : « Imprimer » pose la statistique de la période dans la file des éditions.</summary>
internal sealed class EcrivainStatistiquesExpresso : IEcrivainEcran
{
    public string Procedure => "PROC_STATS";
    public string Ecran => "Statistiques";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Imprimer) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des statistiques : RIG v2 n'a que « {Imprimer} ».");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        if (StatistiquesExpresso.Choix(valeurs, geste.Maintenant) is not { } c)
            return IssueGeste.Refuser(new ChampEnErreur(StatistiquesExpresso.CriterePeriode, "La date de fin doit être supérieure à la date de début. Veuillez modifier la période"));
        if (c.Rang < 0)
            return IssueGeste.Refuser(new ChampEnErreur(StatistiquesExpresso.CritereStatistique, $"« Statistique » : {string.Join(", ", StatistiquesExpresso.Noms)}."));
        var r = await StatistiquesExpresso.CalculerAsync((sql, p) => geste.LireAsync(sql, ct, p), c.Rang, c.Du, c.Au, c.Internes, geste.Maintenant);
        if (r.Lignes.Length == 0 && r.SiVide is { } vide) return IssueGeste.Refuser(vide);
        var total = r.Lignes.Sum(l => l.Montant);
        var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat("STATS", r.Titre, r.Rpt, StatistiquesExpresso.Requete(r), r.Lignes.Length, total), "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        var court = r.Titre.Replace('\n', ' ');
        return new IssueGeste.Fait($"{court} : {r.Lignes.Length} ligne{(r.Lignes.Length > 1 ? "s" : "")}, {CriteresConsultation.Euros(total)}, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {court} »", cle, "a cree", null, new { Etat = r.Rpt, Statistique = StatistiquesExpresso.Noms[r.Rang], Lignes = r.Lignes.Length, Total = total })],
            [cle]) { Editions = [edition] };
    }
}

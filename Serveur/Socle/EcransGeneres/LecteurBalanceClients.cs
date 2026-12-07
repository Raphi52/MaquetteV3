using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Balance des clients » (PROC_CLIBALANCE, menu Expresso) : la balance des comptes clients en compte, type « Cptes standard » (le seul type
/// de ce lot ; les types Web, PC, Greffes et Clients divers restent NON REPRIS, voir EcrivainBalanceClients.cs). Lot 21 du plan-0b5d53ce
/// (05/12/2026).
///
/// SOURCE (ancien RIG) : Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmBalanceClients.frm, cmdImprimer_Click (:280-720) et ses fonctions (:771-916,
/// Insere_Prov :916, Insere_Article :948). Les bornes de dates sont celles de modOutilSQL.bas : CDSup(d) = « d 00:00:00 » (:52), CDInf(d) =
/// « d 23:59:59 » (:30). Les criteres et leurs defauts : m_dtpInitialiser (du 1er du mois a aujourd'hui), chkNonSoldees coche (:130 du designer),
/// chkPV coche (:102).
///
/// LE CALCUL, en une requete (la base V3 : rec.Client pour la fiche, v2.* pour les mouvements) :
///   - ARTICLES (:324-357) : par client, HT = somme(prix x quantite), INPI, BODACC, AUTRES des articles des factures datees dans la periode
///     (CDSup a CDInf). TVA et TTC = la somme des factures du client dans la periode (:329, MAX(FT.TVA / FT.TTC)) -- seulement si le client a
///     un article dans la periode (Insere_Article, :948-978 ; un client sans article n'a ni TVA ni TTC, Insere_Prov :916-946).
///   - PROVISIONS (:364-394) : par client, somme des ventilations de la periode (encaissement joint), sans les paiements PV si chkPV est decoche.
///   - LES DEUX LISTES SE FUSIONNENT (:402-470) : un client a une ligne s'il a un article OU une provision dans la periode. La V3 joint sur
///     l'IDENTIFIANT du client, la VB6 sur l'ABREGE (deux clients qui portent le meme abrege se confondraient ; RIG_DEV en a, REC-013 T01).
///   - CLIENTS SANS MOUVEMENT (:485-520) : tout client de la meme population, non porte par la fusion, avec un solde precedent : sauf le numero
///     de compte 99999999 (toujours exclu ici, meme si « Compte attente inclus » est coche : la VB6 ne le compte qu'a la fusion) et, sans « En
///     sommeil inclus », les clients en sommeil (CLIEN_STATUT = 'S') non modifies depuis le debut de periode (:503-507).
///   - SOLDE PRECEDENT (ChargerSoldes, :782-866, branche std :826-833) : dernier CLIENT_SOLDE date au plus tard le dernier jour de la periode
///     (CDInf du debut), plus les ventilations et factures de la date de ce solde jusqu'au debut (ou, sans solde, toutes celles d'avant).
///   - SOLDE FIN = precedent + provisions - TTC : credit si positif, debit si negatif. Solde debit/credit de la PERIODE = TTC - provisions,
///     meme regle (Insere_Article :963-975, Insere_Prov :925-931).
///   - FILTRES (:653-660) : « Afficher les clients soldes » decoche (= chkNonSoldees coche) ecarte les soldes nuls ; « Non soldees ou soldees
///     durant la periode » ecarte les soldes nuls sans mouvement de la periode (dicMouvementes, :629-640 : articles dates et ventilations datees,
///     sans le filtre PV).
///   - ORDRE : abrege (:698). Les comparaisons sont EXACTES en centimes (la VB6 compare des Double).
/// LES DEFAUTS (cases, « Oui » ou « Non » seulement, cf. web/src/ecrans/formes/commun.tsx) : une case non cochee vaut « Non ». Les libelles
/// des cases « Exclure les paiements PV » et « Afficher les clients soldes » sont l'INVERSE de chkPV et de chkNonSoldees : decoches, ils
/// donnent le defaut de RIG v2 (PV inclus, soldes nuls ecartes).
/// </summary>
internal sealed class LecteurBalanceClients : IRechercheEcran
{
    public string Procedure => "PROC_CLIBALANCE";

    internal const string CritereDebut = "Date de début", CritereFin = "Date de fin", CritereAttente = "Compte attente inclus",
        CritereSommeil = "En sommeil inclus", CriterePv = "Exclure les paiements PV", CritereSoldes = "Afficher les clients soldés",
        CriterePeriode = "Non soldées ou soldées durant la période";

    public IReadOnlyCollection<string> Criteres { get; } =
        [CritereDebut, CritereFin, CritereAttente, CritereSommeil, CriterePv, CritereSoldes, CriterePeriode];

    /// <summary>Comme RIG v2 (frmBalanceClients n'a pas de liste, seulement ses criteres) : aucune ligne a l'ouverture.</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (criteres, refus) = LireCriteres(recherche.Critere, aujourdhui);
        if (criteres is null) return new LignesLues([], 0);
        var sql = $"SELECT TOP ({Math.Max(1, plafond)}) z.*, COUNT(*) OVER () AS Total FROM ({Core(criteres)}) z ORDER BY z.Abrege, z.Id";
        return await LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct);
    }

    /// <summary>
    /// Les criteres de RIG v2, lus d'une saisie (cmdImprimer_Click, :282-300 et m_dtpInitialiser) : les dates (vide = 1er du mois et aujourd'hui),
    /// fin avant debut refusee, et cinq cases « Oui » ou « Non ». Rend le critere refuse et son message, sinon les criteres.
    /// </summary>
    internal static (BalanceCriteres? Criteres, ChampEnErreur? Refus) LireCriteres(Func<string, string?> saisie, DateTime aujourdhui)
    {
        var fin = aujourdhui.Date;
        var debut = new DateTime(fin.Year, fin.Month, 1);
        if (saisie(CritereDebut) is { Length: > 0 } d)
        {
            if (CriteresConsultation.Date(d) is not { } lu)
                return (null, new ChampEnErreur(CritereDebut, $"« {CritereDebut} » : une date (jj/mm/aaaa), « {d} » saisi."));
            debut = lu;
        }
        if (saisie(CritereFin) is { Length: > 0 } f)
        {
            if (CriteresConsultation.Date(f) is not { } lu)
                return (null, new ChampEnErreur(CritereFin, $"« {CritereFin} » : une date (jj/mm/aaaa), « {f} » saisi."));
            fin = lu;
        }
        // Le message de RIG v2 (cmdImprimer_Click, :288-291), au mot pres.
        if (fin < debut)
            return (null, new ChampEnErreur(CritereFin, "La date de fin ne peut pas être inférieure à la date de début. Veuillez vérifier la période saisie."));
        var attente = Coche(saisie, CritereAttente, out var refusAttente);
        if (refusAttente is not null) return (null, refusAttente);
        var sommeil = Coche(saisie, CritereSommeil, out var refusSommeil);
        if (refusSommeil is not null) return (null, refusSommeil);
        var pvExclus = Coche(saisie, CriterePv, out var refusPv);
        if (refusPv is not null) return (null, refusPv);
        var soldesAffiches = Coche(saisie, CritereSoldes, out var refusSoldes);
        if (refusSoldes is not null) return (null, refusSoldes);
        var periode = Coche(saisie, CriterePeriode, out var refusPeriode);
        if (refusPeriode is not null) return (null, refusPeriode);
        // fix-ok: cause LUE dans la source (frmBalanceClients.frm:268 et :273) : les deux options de soldes sont EXCLUSIVES dans la VB6, cocher l'une
        // decoche l'autre. La premiere version de ce fichier appliquait les deux filtres ensemble (Core : deux filtres.Add), que la VB6 ne peut pas
        // envoyer. Si les deux arrivent, la periode l'emporte : elle decoche « soldes nuls ecartes ».
        return (new BalanceCriteres(debut, fin, attente, sommeil, !pvExclus, !soldesAffiches && !periode, periode), null);
    }

    private static bool Coche(Func<string, string?> saisie, string libelle, out ChampEnErreur? refus)
    {
        refus = null;
        var texte = saisie(libelle);
        if (string.IsNullOrWhiteSpace(texte)) return false;
        if (CriteresConsultation.OuiNon(texte) is { } coche) return coche;
        refus = new ChampEnErreur(libelle, $"« {libelle} » : oui ou non, « {texte} » saisi.");
        return false;
    }

    /// <summary>Les lignes de la balance, les filtres de RIG v2 appliques : le texte de la requete est aussi celui de la file des editions.</summary>
    internal static string Core(BalanceCriteres c)
    {
        var d0 = Instant(c.Debut, "00:00:00");
        var d1 = Instant(c.Fin, "23:59:59");
        var dd = Instant(c.Debut, "23:59:59");
        var pv = c.PvInclus ? "" : " AND e.ENCMT_MODE_PAIEMENT <> 'PV'";
        var attente = c.Attente ? "1 = 1" : "c.NumeroCompte <> '99999999'";
        var sommeil = c.Sommeil ? "1 = 1" : $"(c.Statut <> 'S' OR (c.Statut = 'S' AND c.DateDerniereModification > {d0}))";
        var filtres = new List<string>();
        if (c.NonSoldees) filtres.Add("m.X <> 0");
        if (c.PeriodeNonSoldees) filtres.Add("(m.X <> 0 OR m.MvPeriode = 1)");
        var ou = filtres.Count == 0 ? "1 = 1" : string.Join(" AND ", filtres);
        return $"""
            SELECT m.Id, m.Abrege, m.NumeroCompte, m.HT, m.INPI, m.BODACC, m.AUTRE, m.TVA, m.TTC, m.PROV, m.PREC, m.MvPeriode, m.X,
                   CASE WHEN m.TTC - m.PROV > 0 THEN m.TTC - m.PROV ELSE 0 END AS DEB,
                   CASE WHEN m.PROV - m.TTC > 0 THEN m.PROV - m.TTC ELSE 0 END AS CRE,
                   CASE WHEN m.X < 0 THEN -m.X ELSE 0 END AS FIN_DEB,
                   CASE WHEN m.X > 0 THEN m.X ELSE 0 END AS FIN_CRE
            FROM (
                SELECT n.*, n.PREC + n.PROV - n.TTC AS X
                FROM (
                    SELECT c.Id, UPPER(c.Abrege) AS Abrege, c.NumeroCompte,
                           ISNULL(art.HT, 0) AS HT, ISNULL(art.INPI, 0) AS INPI, ISNULL(art.BODACC, 0) AS BODACC, ISNULL(art.AUTRE, 0) AS AUTRE,
                           CASE WHEN art.Cid IS NULL THEN 0 ELSE ISNULL(ft.TVA, 0) END AS TVA,
                           CASE WHEN art.Cid IS NULL THEN 0 ELSE ISNULL(ft.TTC, 0) END AS TTC,
                           ISNULL(prov.Montant, 0) AS PROV,
                           ISNULL(ls.Montant, 0)
                             + ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION v
                                       WHERE v.VENTI_ID_CLIEN = c.Id AND v.VENTI_DATE_VENTILATION < {d0}
                                         AND (ls.SoldeJour IS NULL OR v.VENTI_DATE_VENTILATION >= ls.SoldeJour)), 0)
                             - ISNULL((SELECT SUM(f.FACTU_MONTANT_TTC) FROM v2.FACTURE f
                                       WHERE f.FACTU_ID_CLIEN = c.Id AND f.FACTU_DATE_CREATION < {d0}
                                         AND (ls.SoldeJour IS NULL OR f.FACTU_DATE_CREATION >= ls.SoldeJour)), 0) AS PREC,
                           CASE WHEN EXISTS (SELECT 1 FROM v2.ARTICLE_UTILISE au
                                             WHERE au.ARTUT_ID_CLIEN = c.Id AND au.ARTUT_DATE_CREATION >= {d0} AND au.ARTUT_DATE_CREATION <= {d1})
                                  OR EXISTS (SELECT 1 FROM v2.VENTILATION vx
                                             WHERE vx.VENTI_ID_CLIEN = c.Id AND vx.VENTI_DATE_VENTILATION >= {d0} AND vx.VENTI_DATE_VENTILATION <= {d1})
                                THEN 1 ELSE 0 END AS MvPeriode
                    FROM rec.Client c
                    LEFT JOIN (SELECT a.ARTUT_ID_CLIEN AS Cid, SUM(a.ARTUT_PRIX_UHT * a.ARTUT_QUANTITE) AS HT,
                                      SUM(a.ARTUT_MONTANT_INPI) AS INPI, SUM(a.ARTUT_MONTANT_BODACC) AS BODACC, SUM(a.ARTUT_MONTANT_AUTRE) AS AUTRE
                               FROM v2.ARTICLE_UTILISE a
                               INNER JOIN v2.FACTURE f ON f.FACTU_NUMERO_FACTURE = a.ARTUT_NUMERO_FACTURE
                               WHERE f.FACTU_DATE_CREATION >= {d0} AND f.FACTU_DATE_CREATION < {d1}
                               GROUP BY a.ARTUT_ID_CLIEN) art ON art.Cid = c.Id
                    LEFT JOIN (SELECT f.FACTU_ID_CLIEN AS Cid, SUM(ISNULL(f.FACTU_MONTANT_TVA, 0)) AS TVA, SUM(ISNULL(f.FACTU_MONTANT_TTC, 0)) AS TTC
                               FROM v2.FACTURE f
                               WHERE f.FACTU_DATE_CREATION >= {d0} AND f.FACTU_DATE_CREATION < {d1}
                               GROUP BY f.FACTU_ID_CLIEN) ft ON ft.Cid = c.Id
                    LEFT JOIN (SELECT v.VENTI_ID_CLIEN AS Cid, SUM(v.VENTI_MONTANT) AS Montant
                               FROM v2.VENTILATION v
                               INNER JOIN v2.ENCAISSEMENT e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
                               WHERE v.VENTI_DATE_VENTILATION >= {d0} AND v.VENTI_DATE_VENTILATION < {d1}{pv}
                               GROUP BY v.VENTI_ID_CLIEN) prov ON prov.Cid = c.Id
                    LEFT JOIN (SELECT z.CLISO_ID_CLIEN AS Cid, z.CLISO_MONTANT AS Montant,
                                      CONVERT(DATETIME, CONVERT(DATE, z.CLISO_DATE_SOLDE)) AS SoldeJour
                               FROM (SELECT s.CLISO_ID_CLIEN, s.CLISO_MONTANT, s.CLISO_DATE_SOLDE,
                                            ROW_NUMBER() OVER (PARTITION BY s.CLISO_ID_CLIEN ORDER BY s.CLISO_DATE_SOLDE DESC, s.CLISO_ID_CLISO DESC) AS rn
                                     FROM v2.CLIENT_SOLDE s
                                     WHERE s.CLISO_DATE_SOLDE <= {dd}) z
                               WHERE z.rn = 1) ls ON ls.Cid = c.Id
                    WHERE c.Type = 'C' AND ISNULL(c.Groupe, '') <> 'IN' AND c.EstComptePc = 0 AND c.EstCompteWeb = 0
                      AND (ISNULL(c.Groupe, '') <> 'GR' OR c.CodeGreffe IS NULL)
                      AND (((art.Cid IS NOT NULL OR prov.Cid IS NOT NULL) AND ({attente}))
                           OR (c.NumeroCompte <> '99999999' AND art.Cid IS NULL AND prov.Cid IS NULL AND {sommeil}))
                ) n
            ) m
            WHERE {ou}
            """;
    }

    /// <summary>Les identifiants des clients de la balance : l'ecrivain les compare a ceux de l'ecran (la balance entiere, pas une recherche).</summary>
    internal static string Identifiants(string core) => $"SELECT CAST(z.Id AS varchar(20)) AS Id FROM ({core}) z";

    /// <summary>Les totaux et le nombre de lignes de la balance (la file des editions et son titre en lisent les totaux).</summary>
    internal static string Totaux(string core) => $"""
            SELECT COUNT(*) AS Nb, ISNULL(SUM(z.HT), 0) AS HT, ISNULL(SUM(z.INPI), 0) AS INPI, ISNULL(SUM(z.BODACC), 0) AS BODACC,
                   ISNULL(SUM(z.AUTRE), 0) AS AUTRE, ISNULL(SUM(z.TVA), 0) AS TVA, ISNULL(SUM(z.TTC), 0) AS TTC, ISNULL(SUM(z.PROV), 0) AS PROV,
                   ISNULL(SUM(z.PREC), 0) AS PREC, ISNULL(SUM(z.DEB), 0) AS DEB, ISNULL(SUM(z.CRE), 0) AS CRE,
                   ISNULL(SUM(z.FIN_DEB), 0) AS FIN_DEB, ISNULL(SUM(z.FIN_CRE), 0) AS FIN_CRE
            FROM ({core}) z
            """;

    /// <summary>La borne d'une date, en litteral ISO (CDSup : 00:00:00 ; CDInf : 23:59:59, modOutilSQL.bas:30 et :52).</summary>
    private static string Instant(DateTime jour, string heure) => $"CAST('{jour:yyyy-MM-dd}T{heure}' AS datetime)";

    private static LigneLue Ligne(SqlDataReader r)
    {
        var x = CriteresConsultation.Decimal(r, "X") ?? 0m;
        var abrege = FormeLigne.Texte(r, "Abrege");
        var precisions = FormeLigne.Joindre("compte " + FormeLigne.Texte(r, "NumeroCompte"),
            x < 0 ? $"débiteur {CriteresConsultation.Euros(-x)}" : x > 0 ? $"créditeur {CriteresConsultation.Euros(x)}" : "soldé");
        var etat = x < 0 ? "AFaire" : x > 0 ? "EnCours" : "Validee";
        // Les colonnes du descripteur, dans son ordre : Abrégé, Prix HT, BODACC, INPI, Autres, TVA, Total TTC, Total provisions, Solde débit,
        // Solde crédit, Solde précédent, Solde fin débit, Solde fin crédit (l'ordre des colonnes de RIG v2, ABREGE_CLIEN... SOLDE_FIN_CREDIT).
        // L'Id du client : le geste « Visualiser » porte les lignes a l'ecran (FormeEtat.tsx, visibles) ; sans Id, il n'irait pas a la base.
        return new LigneLue(abrege, precisions, "Standard", etat, [])
        {
            Id = Convert.ToString(r["Id"], CultureInfo.InvariantCulture),
            Valeurs =
            [
                abrege, Nombre(r, "HT"), Nombre(r, "BODACC"), Nombre(r, "INPI"), Nombre(r, "AUTRE"), Nombre(r, "TVA"), Nombre(r, "TTC"),
                Nombre(r, "PROV"), Nombre(r, "DEB"), Nombre(r, "CRE"), Nombre(r, "PREC"), Nombre(r, "FIN_DEB"), Nombre(r, "FIN_CRE"),
            ],
        };
    }

    private static string Nombre(SqlDataReader r, string colonne)
        => (CriteresConsultation.Decimal(r, colonne) ?? 0m).ToString("0.00", CultureInfo.InvariantCulture);
}

/// <summary>Les criteres de la balance : la periode (du, au), les options de RIG v2 (attente, sommeil, PV, non soldes, non soldes ou soldes
/// durant la periode). <paramref name="PvInclus"/> et <paramref name="NonSoldees"/> sont les sens POSITIFS des cases (voir le libelle).</summary>
internal sealed record BalanceCriteres(DateTime Debut, DateTime Fin, bool Attente, bool Sommeil, bool PvInclus, bool NonSoldees, bool PeriodeNonSoldees);

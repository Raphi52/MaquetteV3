using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Balance des clients » (PROC_CLIBALANCE, menu Expresso) : la balance des comptes clients en compte, dans les cinq types de
/// frmBalanceClients (Cptes standard, Cptes WEB, Cptes PC, Cptes Greffes, Clts divers). Lot 21 du plan-0b5d53ce (05/12/2026).
///
/// SOURCE (ancien RIG) : Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmBalanceClients.frm, cmdImprimer_Click (:280-720) et ses fonctions (:771-916,
/// Insere_Prov :916, Insere_Article :948). Les bornes de dates sont celles de modOutilSQL.bas : CDSup(d) = « d 00:00:00 » (:52), CDInf(d) =
/// « d 23:59:59 » (:30). Les criteres et leurs defauts : m_dtpInitialiser (du 1er du mois a aujourd'hui), chkNonSoldees coche (:130 du designer),
/// chkPV coche (:102).
///
/// LE CALCUL, en une requete (la base V3 : fac.ClientNomme pour la fiche, v2.* pour les mouvements) :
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
/// LES CINQ TYPES (frmBalanceClients.frm:336-353, :374-391, :488-500, :711-727) :
///   - Cptes standard : clients en compte (CLIEN_TYPE 'C') hors PC et hors WEB, greffes exclus ; soldes precedents depuis CLIENT_SOLDE ;
///   - Cptes WEB : comptes WEB (CLIEN_IS_COMPTE_WEB = 1) ; soldes depuis CLIENT_SOLDE, comme le standard (:871) ;
///   - Cptes PC : comptes PC (CLIEN_IS_COMPTE_PC = 1) ; soldes RECALCULES (VA - FA, depuis toujours : dicSoldes, :889-916), sans CLIENT_SOLDE ;
///   - Cptes Greffes : groupe GR avec code greffe ; soldes depuis CLIENT_SOLDE (:871) ;
///   - Clts divers : tout ce qui n'est pas client en compte (CLIEN_TYPE &lt;&gt; 'C') hors PC et WEB ; soldes recalcules, et seulement les clients
///     mouvementes sur la periode (:912-914) ; pas de clients sans mouvement (:482), mais la ligne « * Préc. * » (:553-598) : la somme des soldes
///     precedents des debiteurs (type 'D') qui n'ont aucun mouvement dans la periode. Elle est toujours presente, comme dans la VB6.
/// Dans la base V3, la ligne « * Préc. * » porte l'identifiant <see cref="LignePrecedente"/> (aucun client ne l'a) : le pont exige un identifiant de
/// ligne pour « Visualiser », et l'ecrivain l'ecarte de la comparaison avec les lignes a l'ecran.
///
/// LES DEFAUTS (cases, « Oui » ou « Non » seulement, cf. web/src/ecrans/formes/commun.tsx) : une case non cochee vaut « Non ». Les libelles
/// des cases « Exclure les paiements PV » et « Afficher les clients soldes » sont l'INVERSE de chkPV et de chkNonSoldees : decoches, ils
/// donnent le defaut de RIG v2 (PV inclus, soldes nuls ecartes).
/// </summary>
internal sealed class LecteurBalanceClients : IRechercheEcran
{
    public string Procedure => "PROC_CLIBALANCE";

    internal const string CritereDebut = "Date de début", CritereFin = "Date de fin", CritereType = "Type de balance",
        CritereAttente = "Compte attente inclus", CritereSommeil = "En sommeil inclus", CriterePv = "Exclure les paiements PV",
        CritereSoldes = "Afficher les clients soldés", CriterePeriode = "Non soldées ou soldées durant la période";

    /// <summary>L'identifiant de la ligne « * Préc. * » (Clts divers) : aucun client n'a l'identifiant 0.</summary>
    internal const int LignePrecedente = 0;

    /// <summary>Le tri des lignes : la ligne « * Préc. * » en dernier, puis l'abrégé (frmBalanceClients.frm:698 ; la ligne ajoutée à la fin, :553).</summary>
    internal const string Ordre = "CASE WHEN z.Id = 0 THEN 1 ELSE 0 END, z.Abrege, z.Id";

    public IReadOnlyCollection<string> Criteres { get; } =
        [CritereDebut, CritereFin, CritereType, CritereAttente, CritereSommeil, CriterePv, CritereSoldes, CriterePeriode];

    /// <summary>Comme RIG v2 (frmBalanceClients n'a pas de liste, seulement ses criteres) : aucune ligne a l'ouverture.</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (criteres, refus) = LireCriteres(recherche.Critere, aujourdhui);
        if (criteres is null) return new LignesLues([], 0);
        var sql = $"SELECT TOP ({Math.Max(1, plafond)}) z.*, COUNT(*) OVER () AS Total FROM ({Core(criteres)}) z ORDER BY {Ordre}";
        return await LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct);
    }

    /// <summary>
    /// Les criteres de RIG v2, lus d'une saisie (cmdImprimer_Click, :282-300 et m_dtpInitialiser) : les dates (vide = 1er du mois et aujourd'hui),
    /// fin avant debut refusee, le type de balance (une des cinq cases), et cinq cases « Oui » ou « Non ». Rend le critere refuse et son message,
    /// sinon les criteres.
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
        var choisi = (saisie(CritereType) ?? "").Trim();
        if (LireType(choisi) is not { } type)
            return (null, new ChampEnErreur(CritereType, $"« {CritereType} » : « {choisi} » n'est pas un type de balance."));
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
        return (new BalanceCriteres(debut, fin, type, attente, sommeil, !pvExclus, !soldesAffiches && !periode, periode), null);
    }

    /// <summary>Le type de balance d'un choix d'écran (« Cptes WEB »...) ; vide ou « Cptes standard » : le standard (:711). Null : un choix inconnu.</summary>
    internal static TypeBalance? LireType(string choisi) => choisi switch
    {
        "" or "Cptes standard" => TypeBalance.Standard,
        "Cptes WEB" => TypeBalance.Web,
        "Cptes PC" => TypeBalance.Pc,
        "Cptes Greffes" => TypeBalance.Greffe,
        "Clts divers" => TypeBalance.Divers,
        _ => null,
    };

    /// <summary>Le titre de l'edition de chaque type (frmBalanceClients.frm:712-727, les libelles des titres Crystal).</summary>
    internal static string Titre(TypeBalance type) => type switch
    {
        TypeBalance.Web => "Balance des comptes WEB",
        TypeBalance.Pc => "Balance des comptes PC",
        TypeBalance.Greffe => "Balance des clients Greffes",
        TypeBalance.Divers => "Balance des clients divers",
        _ => "Balance des clients en compte",
    };

    private static bool Coche(Func<string, string?> saisie, string libelle, out ChampEnErreur? refus)
    {
        refus = null;
        var texte = saisie(libelle);
        if (string.IsNullOrWhiteSpace(texte)) return false;
        if (CriteresConsultation.OuiNon(texte) is { } coche) return coche;
        refus = new ChampEnErreur(libelle, $"« {libelle} » : oui ou non, « {texte} » saisi.");
        return false;
    }

    /// <summary>
    /// Les clients de la population du type (frmBalanceClients.frm:336-353 et :374-391) : un client en compte hors PC et WEB, greffes exclus, pour
    /// le standard ; le compte WEB ; le compte PC ; le groupe GR avec code greffe ; et pour les divers tout ce qui n'est pas un client en compte.
    /// </summary>
    private static string Population(TypeBalance type) => type switch
    {
        TypeBalance.Web => "c.Type = 'C' AND ISNULL(c.Groupe, '') <> 'IN' AND c.EstCompteWeb = 1",
        TypeBalance.Pc => "c.Type = 'C' AND ISNULL(c.Groupe, '') <> 'IN' AND c.EstComptePc = 1",
        TypeBalance.Greffe => "c.Type = 'C' AND ISNULL(c.Groupe, '') <> 'IN' AND c.EstComptePc = 0 AND c.EstCompteWeb = 0 AND c.Groupe = 'GR' AND c.CodeGreffe IS NOT NULL",
        TypeBalance.Divers => "c.Type <> 'C' AND ISNULL(c.Groupe, '') <> 'IN' AND c.EstComptePc = 0 AND c.EstCompteWeb = 0",
        _ => "c.Type = 'C' AND ISNULL(c.Groupe, '') <> 'IN' AND c.EstComptePc = 0 AND c.EstCompteWeb = 0 AND (ISNULL(c.Groupe, '') <> 'GR' OR c.CodeGreffe IS NULL)",
    };

    /// <summary>Les soldes precedents lus dans CLIENT_SOLDE : standard, WEB et greffes (:871). PC et divers les recalculent (:889-916).</summary>
    private static bool SoldesDeLaBase(TypeBalance type) => type is not (TypeBalance.Pc or TypeBalance.Divers);

    /// <summary>Les lignes de la balance, les filtres de RIG v2 appliques : le texte de la requete est aussi celui de la file des editions.</summary>
    internal static string Core(BalanceCriteres c)
    {
        var d0 = Instant(c.Debut, "00:00:00");
        var d1 = Instant(c.Fin, "23:59:59");
        var dd = Instant(c.Debut, "23:59:59");
        var pv = c.PvInclus ? "" : " AND e.ENCMT_MODE_PAIEMENT <> 'PV'";
        var attente = c.Attente ? "1 = 1" : "c.NumeroCompte <> '99999999'";
        var sommeil = c.Sommeil ? "1 = 1" : $"(c.Statut <> 'S' OR (c.Statut = 'S' AND c.DateDerniereModification > {d0}))";
        // Les divers n'ont pas de clients sans mouvement (frmBalanceClients.frm:482) : leur ligne « * Préc. * » en tient lieu.
        var sansMouvement = c.Type == TypeBalance.Divers ? "1 = 0"
            : $"(c.NumeroCompte <> '99999999' AND art.Cid IS NULL AND prov.Cid IS NULL AND {sommeil})";
        // Sans CLIENT_SOLDE (PC, divers) : aucune ligne du solde de la base, donc le solde precedent est recalcule depuis toujours.
        var soldesBase = SoldesDeLaBase(c.Type) ? "" : " AND 1 = 0";
        var filtres = new List<string>();
        if (c.NonSoldees) filtres.Add("m.X <> 0");
        if (c.PeriodeNonSoldees) filtres.Add("(m.X <> 0 OR m.MvPeriode = 1)");
        var ou = filtres.Count == 0 ? "1 = 1" : string.Join(" AND ", filtres);
        var precedente = c.Type == TypeBalance.Divers ? $"UNION ALL {PrecedenteDivers(d0, d1)}" : "";
        return $"""
            SELECT u.Id, u.Abrege, u.NumeroCompte, u.HT, u.INPI, u.BODACC, u.AUTRE, u.TVA, u.TTC, u.PROV, u.PREC, u.MvPeriode, u.X,
                   CASE WHEN u.TTC - u.PROV > 0 THEN u.TTC - u.PROV ELSE 0 END AS DEB,
                   CASE WHEN u.PROV - u.TTC > 0 THEN u.PROV - u.TTC ELSE 0 END AS CRE,
                   CASE WHEN u.X < 0 THEN -u.X ELSE 0 END AS FIN_DEB,
                   CASE WHEN u.X > 0 THEN u.X ELSE 0 END AS FIN_CRE
            FROM (
                SELECT m.Id, m.Abrege, m.NumeroCompte, m.HT, m.INPI, m.BODACC, m.AUTRE, m.TVA, m.TTC, m.PROV, m.PREC, m.MvPeriode, m.X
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
                        FROM fac.ClientNomme c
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
                                   FROM (SELECT s.IdClient AS CLISO_ID_CLIEN, s.Montant AS CLISO_MONTANT, s.DateSolde AS CLISO_DATE_SOLDE,
                                                ROW_NUMBER() OVER (PARTITION BY s.IdClient ORDER BY s.DateSolde DESC, s.Id DESC) AS rn
                                         FROM fac.SoldeClient s
                                         WHERE s.DateSolde <= {dd}) z
                                   WHERE z.rn = 1{soldesBase}) ls ON ls.Cid = c.Id
                        WHERE {Population(c.Type)}
                          AND (((art.Cid IS NOT NULL OR prov.Cid IS NOT NULL) AND ({attente})) OR {sansMouvement})
                    ) n
                ) m
                WHERE {ou}
                {precedente}
            ) u
            """;
    }

    /// <summary>
    /// La ligne « * Préc. * » des divers (frmBalanceClients.frm:553-598) : pour les debiteurs (type 'D') qui n'ont ni facture ni ventilation dans
    /// la periode, la somme de leurs ventilations moins celle de leurs factures, d'avant le debut. Toujours presente, comme la VB6, qui l'ajoute
    /// meme a zero. Ses colonnes sont celles de <see cref="Core"/> : seul le solde precedent (et le solde de fin) n'est pas nul.
    /// </summary>
    private static string PrecedenteDivers(string d0, string d1)
    {
        var debiteurs = $"""
            SELECT d.Id FROM fac.ClientNomme d WHERE d.Type = 'D'
              AND NOT EXISTS (SELECT 1 FROM v2.FACTURE x WHERE x.FACTU_ID_CLIEN = d.Id AND x.FACTU_DATE_CREATION >= {d0} AND x.FACTU_DATE_CREATION < {d1})
              AND NOT EXISTS (SELECT 1 FROM v2.VENTILATION y WHERE y.VENTI_ID_CLIEN = d.Id AND y.VENTI_DATE_VENTILATION >= {d0} AND y.VENTI_DATE_VENTILATION < {d1})
            """;
        return $"""
            SELECT CAST({LignePrecedente} AS int) AS Id, CAST(N'* Préc. *' AS varchar(10)) AS Abrege, CAST('' AS varchar(15)) AS NumeroCompte,
                   CAST(0 AS money) AS HT, CAST(0 AS money) AS INPI, CAST(0 AS money) AS BODACC, CAST(0 AS money) AS AUTRE,
                   CAST(0 AS money) AS TVA, CAST(0 AS money) AS TTC, CAST(0 AS money) AS PROV, p.Montant AS PREC, CAST(0 AS int) AS MvPeriode,
                   p.Montant AS X
            FROM (SELECT ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION v
                                 WHERE v.VENTI_ID_CLIEN IN ({debiteurs}) AND v.VENTI_DATE_VENTILATION < {d0}), 0)
                         - ISNULL((SELECT SUM(f.FACTU_MONTANT_TTC) FROM v2.FACTURE f
                                   WHERE f.FACTU_ID_CLIEN IN ({debiteurs}) AND f.FACTU_DATE_CREATION < {d0}), 0) AS Montant) p
            """;
    }

    /// <summary>Les identifiants des clients de la balance : l'ecrivain les compare a ceux de l'ecran (la balance entiere, pas une recherche).</summary>
    internal static string Identifiants(string core) => $"SELECT CAST(z.Id AS varchar(20)) AS Id FROM ({core}) z WHERE z.Id <> {LignePrecedente}";

    /// <summary>
    /// Les totaux de la balance (la file des editions et son titre en lisent les totaux). Nb : les lignes (la VB6 n'imprime rien sans ligne, :216-218) ;
    /// Clients : les clients, sans la ligne « * Préc. * ».
    /// </summary>
    internal static string Totaux(string core) => $"""
            SELECT COUNT(*) AS Nb, ISNULL(SUM(CASE WHEN z.Id <> {LignePrecedente} THEN 1 ELSE 0 END), 0) AS Clients,
                   ISNULL(SUM(z.HT), 0) AS HT, ISNULL(SUM(z.INPI), 0) AS INPI, ISNULL(SUM(z.BODACC), 0) AS BODACC,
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
        var id = Convert.ToString(r["Id"], CultureInfo.InvariantCulture);
        var precisions = id == LignePrecedente.ToString(CultureInfo.InvariantCulture)
            ? "soldes précédents des débiteurs sans mouvement (« * Préc. * »)"
            : FormeLigne.Joindre("compte " + FormeLigne.Texte(r, "NumeroCompte"),
                x < 0 ? $"débiteur {CriteresConsultation.Euros(-x)}" : x > 0 ? $"créditeur {CriteresConsultation.Euros(x)}" : "soldé");
        var etat = x < 0 ? "AFaire" : x > 0 ? "EnCours" : "Validee";
        // Les colonnes du descripteur, dans son ordre : Abrégé, Prix HT, BODACC, INPI, Autres, TVA, Total TTC, Total provisions, Solde débit,
        // Solde crédit, Solde précédent, Solde fin débit, Solde fin crédit (l'ordre des colonnes de RIG v2, ABREGE_CLIEN... SOLDE_FIN_CREDIT).
        // L'Id du client : le geste « Visualiser » porte les lignes a l'ecran (FormeEtat.tsx, visibles) ; sans Id, il n'irait pas a la base.
        return new LigneLue(abrege, precisions, "Standard", etat, [])
        {
            Id = id,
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

/// <summary>Les types de balance de frmBalanceClients (les cinq cases d'option, exclusives).</summary>
internal enum TypeBalance { Standard, Web, Pc, Greffe, Divers }

/// <summary>Les criteres de la balance : la periode (du, au), le type, les options de RIG v2 (attente, sommeil, PV, non soldes, non soldes ou soldes
/// durant la periode). <paramref name="PvInclus"/> et <paramref name="NonSoldees"/> sont les sens POSITIFS des cases (voir le libelle).</summary>
internal sealed record BalanceCriteres(DateTime Debut, DateTime Fin, TypeBalance Type, bool Attente, bool Sommeil, bool PvInclus, bool NonSoldees,
                                       bool PeriodeNonSoldees);

using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LA TVA DE L'EXPRESSO : LE CALCUL DU MOIS, L'ÉDITION ET LA VALIDATION (lot 23 du plan-0b5d53ce, « Expresso 4/6 », 10-11/12/2026).
// Descripteur : Pont/EcransGeneres/ExpressoComptabilite.cs (PROC_JTVA) ; lignes de l'état : LecteurComptabiliteGenerale.cs (LecteurTvaMensuelle,
// LectureTva). Mode d'emploi : EcrivainEcran.cs. Tout s'écrit dans les tables de RIG v2 (ENCAISSEMENT, ARTICLE_UTILISE, PARAMETRE_FACTURATION,
// COMPTA_LIGNE_ECRITURE, COMPTA_COMPTEUR), dans la transaction et le journal des gestes du socle.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso (numéros de ligne du fichier) :
//   - LE CALCUL (CalculTvaV2) : FrmEditionTVA.frm CmdImpMois_Click (:1326-1721) -- le mois jour par jour : les dates de TVA du dernier jour du mois
//     remises à NULL (:1352-1358), la période précédente non validée (question, :1366-1370), les factures et encaissements non figés (:1373-1391),
//     les comptes clients en 8 et les clients non assujettis (refus en comptabilité de trésorerie, question sinon : :1393-1437) ; pour chaque jour :
//     ModGestionTva.bas Charger_ClientDivers (:95-593 : les encaissements des clients divers et internes, les factures de leurs affaires, les factures
//     encaissées avant la période, les autres taux) et Charger_ClientCompte (:627-934 : les encaissements des clients en compte, leurs factures
//     d'avant le mois) ; verifsicompta (FrmEditionTVA.frm:790-835) ; EdTVAClientDivers (:2541-2735) et EdFactClientDivers (:2930-3067),
//     EdFactSansEncais (:3069-3201), EdTVAClientCompte (:2309-2491), EstPremierDansCompte (:2267-2307) et EdFactClientCompte (:2796-2928),
//     m_CumulLigne_Pure (:4333-4387) ; Synthèse (:3890-4116 : les autres taux retirés du taux principal) et CalculCumul / AffecteCumulSegment
//     (:3789-3888 : la recette affectée aux taux 18,6, 20,6, 19,6, le reste au taux principal) ; puis ARTUT_DATE_TVA et ENCMT_DATE_TVA du jour
//     au dernier jour du mois (:1591-1652, « comme si on était en définitif ») ; SynthèseMensuelle (:3273-3733) : les résultats du jour arrondis
//     au centime et cumulés par taux (RecapMois), écrits dans PARAMETRE_FACTURATION « Tmmaaaa<n> » (« Récap TVA », « TVA/recette/émoluments/
//     BODACC/INPI/débours/taux » au format Str() de VB, :3713-3726). Le taux principal : PARAMETRAGE EXPRESSO_TX_TVA_PRINCIPAL (Form_Load :2027-2028).
//     Les montants sont calculés en double et arrondis au pair (Round de VB) ; les sommes SQL de type money le sont en décimal, comme le Currency
//     de VB.
//   - LA VALIDATION (FrmEditionTVA.frm cmdValider_Click :1752-1970) : la période déjà validée, les périodes précédentes non validées (question),
//     au moins un brouillon (« Il est impératif d'avoir édité au moins une fois l'état mensuel de Tva pour valider »), CmdCharger_Click
//     (:619-788 : le mois entier, verifsicompta), puis toutes les dates de TVA du mois et « Tmmaaaa9 » = « Validée ».
//   - EN COMPTABILITÉ DE TRÉSORERIE (GRPAR_COMPTA_TRESO_USED, le cas de RIG_DEV), frmComptaEdition.frm m_ImprTVA (:2568-2999) : les régularisations
//     REG du mois (question, :2588-2607), l'exercice ouvert du mois, les encaissements remis et comptabilisés (m_RenvoyerListeMoisProbleme
//     :3660-3690), le paramétrage des comptes de la TVA, les comptes 44551000 et 44567000 ; un brouillon déjà fait se reprend ou se refait
//     (m_VerifSiResultatDispo :3711-3733) ; l'état « Edition mensuelle » (m_TVACrystal :3233-3383, Expresso_TVAEtat.rpt) ; en définitif, la pièce
//     de ventilation de la TVA (m_CreationPieceValidTVA :3001-3156, m_MouvementerCompte :3195-3231 : « Ventilation auto (<mois>) », une ou deux
//     pièces au journal GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA, l'écart de moins de 10 centimes porté sur la première ligne), la pièce de solde
//     des comptes 4457 et 4456 vers 44551000 ou 44567000, les lignes de l'exercice jusqu'à la fin du mois figées, l'état de contrôle
//     (m_TVAControleCrystal :3385-3658, Expresso_TVAControle.rpt) et le paiement de la TVA (question : 44551000 au débit, la banque
//     GRPAR_COMPTA_COMPTE_BANQUE_PAIEMENT_TVA au crédit, arrondi à l'euro, la lettre-chèque du fournisseur de 44551000 si GRPAR_LC_SI_PAIE_TVA).
// Les états Crystal se posent dans la file des éditions (EditionsEtatsV2.PoserAsync) ; le classeur Excel du brouillon de RIG v2
// (« <ville><mm><aaaa>-brouillon.xls », :1690-1694) est rendu sur le poste en .xlsx (ClasseurExcel) : une ligne par taux et par jour, puis le
// résultat mensuel, les colonnes de la synthèse de RIG v2. Les questions de RIG v2 sont les cases de l'écran : sans elles, la case est en rouge.
// Dans la base V3, CLIENT est rec.Client (Id, Abrege, NumeroCompte, Type, AssujettiTva, Groupe) et GREFFE_PARAMETRE soc.ParametreGreffe.
// ÉCARTS NOMMÉS : le classeur de RIG v2 détaille aussi chaque encaissement et chaque facture du jour (feuille « Détail TVA ») ; celui de la V3
// porte la synthèse (les montants écrits). Les journaux de caisse, de régularisation, de remboursement et des ventes cochés avec la TVA
// (:2941-2997) s'éditent depuis « Journal de caisse » et « Journal des ventes » (lot 22). Le cas « Toulon » (cmdCalculRegulToulon, :318-592)
// et l'export QUADRATUS (:837-1272) ne sont pas repris (aucun greffe du plan ne les a).
// ============================================================

/// <summary>Le calcul de la TVA d'un mois et sa validation, comme FrmEditionTVA et ModGestionTva (voir l'en-tête).</summary>
internal sealed class CalculTvaV2
{
    private readonly GesteEnCours geste;
    private readonly CancellationToken ct;
    private readonly bool greffe3902;
    private readonly bool notifications;

    /// <summary>EXPRESSO_TX_TVA_PRINCIPAL (« 20 » par défaut) et 1 + taux / 100 (Form_Load :2027-2028).</summary>
    internal double TauxPrincipal { get; }
    private double TauxPrincipalCalcul => 1 + TauxPrincipal / 100;

    private CalculTvaV2(GesteEnCours geste, CancellationToken ct, double taux, bool greffe3902, bool notifications)
        => (this.geste, this.ct, TauxPrincipal, this.greffe3902, this.notifications) = (geste, ct, taux, greffe3902, notifications);

    internal static async Task<CalculTvaV2> CreerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var lu = (await FacturationV2.ReglageAsync(geste, "EXPRESSO_TX_TVA_PRINCIPAL", ct))?.Trim().Replace(',', '.');
        var taux = double.TryParse(lu, NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : 20;
        var ntf = await DemandeClotureeV2.TableAsync(geste, "v2.NOTIFICATION_RCS_XML", ct) && await DemandeClotureeV2.TableAsync(geste, "v2.CODE_GREFFE", ct);
        return new CalculTvaV2(geste, ct, taux, await BodaccV2.CodeGreffeAsync(geste, ct) == "3902", ntf);
    }

    /// <summary>StructEncais (ModGestionTva.bas:21-35) : une ligne de ventilation d'un encaissement.</summary>
    internal sealed class Encaissement
    {
        public long Affaire; public string Compte = ""; public DateTime Date; public double Montant, MontantVentil; public int Id;
        public string Origine = ""; public DateTime? DateCompta;
    }

    /// <summary>StructFact (ModGestionTva.bas:37-55) : une facture et ses montants.</summary>
    internal sealed class Facture
    {
        public DateTime Date; public DateTime? DateCompta; public string Compte = ""; public string Affaire = ""; public double Emol, TvaEmol, Bodacc, Inpi, Debours;
        public bool EncaisAnte; public string Numero = ""; public double Taux; public bool Affiche; public bool Vide = true;
    }

    /// <summary>TabAutresTVA d'un jour ou TabAutresTVATotal : six taux au plus, leur TTC et leurs débours (AjouteAutreTaux, ModGestionTva.bas:595-625).</summary>
    internal sealed class AutresTaux
    {
        internal readonly double[] Taux = [-1, -1, -1, -1, -1, -1];
        internal readonly double[] Ttc = new double[6], Debours = new double[6];

        internal void Ajouter(double taux, double ttc, double debours)
        {
            for (var i = 0; i < 6; i++)
            {
                if (Taux[i] == taux) { Ttc[i] += ttc; Debours[i] += debours; return; }
                if (Taux[i] == -1) { Taux[i] = taux; Ttc[i] = ttc; Debours[i] = debours; return; }
            }
        }

        internal int Nombre => Taux.Count(t => t >= 0);
    }

    /// <summary>Ce que Charger_ClientDivers et Charger_ClientCompte rangent : TabEncais, TabFact (deux places vides en tête, comme le ReDim(1)
    /// de VB), tabAutresFact, TabEncaisCpt et TabFactCpt (une place vide en tête).</summary>
    internal sealed class Chargement
    {
        internal readonly List<Encaissement> Divers = [];
        internal readonly List<Facture> FactDivers = [new(), new()];
        internal readonly List<string> AutresFactures = [];
        internal readonly List<Encaissement> Compte = [];
        internal readonly List<Facture> FactCompte = [new()];
        internal bool EncaisDivers => Divers.Count > 0;
        internal bool EncaisCompte => Compte.Count > 0;
    }

    /// <summary>Le résultat d'un taux (ResultatTVA, ModGestionTva.bas:8-17), une ligne « Tmmaaaa<n> ».</summary>
    internal sealed record Resultat(double Taux, double MtTva, double RecetteTtc, double EmolTtc, double Bodacc, double Inpi, double Debours)
    {
        internal double ProvNUtil => RecetteTtc - EmolTtc - Bodacc - Inpi - Debours;
    }

    /// <summary>Une ligne du classeur du brouillon : le jour (null pour le mois), le taux et les colonnes de la synthèse.</summary>
    internal sealed record LigneSynthese(DateTime? Jour, double Taux, double MtTva, double Recette, double Emol, double Bodacc, double Inpi, double Debours);

    private static double Arrondi(double x) => Math.Round(x, 2, MidpointRounding.ToEven);
    private static double D(object o) => o is DBNull ? 0 : Convert.ToDouble(o, CultureInfo.InvariantCulture);
    private static decimal M(object o) => o is DBNull ? 0m : Convert.ToDecimal(o, CultureInfo.InvariantCulture);
    private static DateTime Debut(DateTime d) => d.Date;
    private static DateTime Fin(DateTime d) => d.Date.AddSeconds(86399);
    internal static DateTime DernierJour(DateTime mois) => new DateTime(mois.Year, mois.Month, 1).AddMonths(1).AddDays(-1);

    /// <summary>Un taux lu en real (ARTUT_TAUX_TVA, R_CODEGREFFE_TAUX_TVA) devenu chaîne puis nombre, comme CStr(Single) puis CDbl de VB.</summary>
    private static double TauxTexte(object o) => o is DBNull ? 0 : double.Parse(Convert.ToSingle(o, CultureInfo.InvariantCulture).ToString("G7", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>Le taux d'une facture (Charger_*, :265-269) : le Single lu comparé en double au taux principal et à 18,6, 19,6, 20,6 ; sinon le principal.</summary>
    private double TauxFacture(object o)
    {
        if (o is DBNull) return TauxPrincipal;
        var lu = (double)Convert.ToSingle(o, CultureInfo.InvariantCulture);
        return lu != TauxPrincipal && lu != 18.6 && lu != 19.6 && lu != 20.6 ? TauxPrincipal : TauxTexte(o);
    }

    private async Task<List<object[]>> LireAsync(string sql, params SqlParameter[] p)
    {
        var lus = new List<object[]>();
        await using var r = await geste.LireAsync(sql, ct, p);
        while (await r.ReadAsync(ct))
        {
            var v = new object[r.FieldCount];
            r.GetValues(v);
            lus.Add(v);
        }
        return lus;
    }

    /// <summary>Charger_ClientDivers puis Charger_ClientCompte pour la période [<paramref name="debut"/>, <paramref name="fin"/>] ; les autres taux
    /// vont au jour <paramref name="jour"/> et au mois.</summary>
    internal async Task<Chargement> ChargerAsync(DateTime debut, DateTime fin, AutresTaux jour, AutresTaux mois)
    {
        var ch = new Chargement();
        var finFacture = Fin(DernierJour(fin));
        void Autre(double taux, double ttc, double debours) { jour.Ajouter(taux, ttc, debours); mois.Ajouter(taux, ttc, debours); }

        // Charger_ClientDivers (:193-216) : les encaissements des clients divers et internes assujettis, hors PV.
        foreach (var r in await LireAsync("""
            SELECT v.VENTI_ID_AFFRE, v.VENTI_MONTANT, e.ENCMT_MONTANT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_ORIGINE, e.ENCMT_ID_ENCMT,
                   e.ENCMT_DATE_COMPTABILISATION, c.Abrege
            FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT INNER JOIN rec.Client AS c ON v.VENTI_ID_CLIEN = c.Id
            WHERE e.ENCMT_MODE_PAIEMENT <> 'PV' AND c.Type IN ('D', 'I') AND c.AssujettiTva = 1 AND e.ENCMT_DATE_TVA IS NULL
              AND e.ENCMT_DATE_ENCAISSEMENT BETWEEN @du AND @au
            ORDER BY v.VENTI_ID_AFFRE, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_ID_ENCMT, v.VENTI_ID_VENTI
            """, new SqlParameter("@du", Debut(debut)), new SqlParameter("@au", Fin(fin))))
            ch.Divers.Add(new Encaissement
            {
                Affaire = r[0] is DBNull ? 0 : Convert.ToInt64(r[0], CultureInfo.InvariantCulture), MontantVentil = (double)M(r[1]), Montant = (double)M(r[2]),
                Date = ((DateTime)r[3]).Date, Origine = r[4] as string ?? "", Id = Convert.ToInt32(r[5], CultureInfo.InvariantCulture),
                DateCompta = r[6] as DateTime?, Compte = (r[7] as string ?? "").Trim(),
            });

        if (ch.EncaisDivers)
        {
            // OPT-3 (:269-285) : les affaires des encaissements, sans doublon ni 0.
            var affaires = ch.Divers.Select(e => e.Affaire).Where(a => a != 0).Distinct().ToList();
            var liste = affaires.Count == 0 ? "-1" : string.Join(",", affaires.Select(a => a.ToString(CultureInfo.InvariantCulture)));
            // Les factures de ces affaires (:287-342).
            foreach (var r in await LireAsync($"""
                SELECT d.DMND_ID_AFFRE, SUM(a.ARTUT_MONTANT_INPI), SUM(a.ARTUT_MONTANT_BODACC), SUM(a.ARTUT_MONTANT_AUTRE), f.FACTU_DATE_CREATION,
                       f.FACTU_DATE_COMPTABILISATION, ISNULL(f.FACTU_MONTANT_TTC, 0), ISNULL(f.FACTU_MONTANT_TVA, 0), f.FACTU_NUMERO_FACTURE, MAX(a.ARTUT_TAUX_TVA)
                FROM v2.ARTICLE_UTILISE AS a INNER JOIN v2.FACTURE AS f ON a.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE
                INNER JOIN v2.DEMANDE AS d ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE INNER JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN
                WHERE d.DMND_ID_AFFRE IN ({liste}) AND d.DMND_ETAT_DEMANDE NOT IN ('Q', 'A') AND c.Type <> 'C' AND f.FACTU_DATE_CREATION <= @fin
                  AND a.ARTUT_DATE_TVA IS NULL
                GROUP BY d.DMND_ID_AFFRE, d.DMND_NUM_DEMANDE, f.FACTU_DATE_CREATION, f.FACTU_DATE_COMPTABILISATION, f.FACTU_MONTANT_TTC, f.FACTU_MONTANT_TVA,
                         f.FACTU_NUMERO_FACTURE, f.FACTU_ID_CLIEN
                ORDER BY d.DMND_ID_AFFRE, f.FACTU_DATE_CREATION, d.DMND_NUM_DEMANDE, f.FACTU_NUMERO_FACTURE
                """, new SqlParameter("@fin", finFacture)))
                ch.FactDivers.Add(FactureLue(r, Convert.ToString(r[0], CultureInfo.InvariantCulture) ?? "", false));
            // Les articles d'un autre taux de ces affaires (:344-357).
            foreach (var r in await LireAsync(AutresTauxSql($"""
                INNER JOIN v2.DEMANDE AS d ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE INNER JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN
                WHERE d.DMND_ID_AFFRE IN ({liste}) AND d.DMND_ETAT_DEMANDE NOT IN ('Q', 'A') AND c.Type <> 'C' AND f.FACTU_DATE_CREATION <= @fin
                  AND a.ARTUT_DATE_TVA IS NULL
                """), new SqlParameter("@fin", finFacture), new SqlParameter("@principal", TauxPrincipal)))
            {
                Autre(TauxTexte(r[1]), (double)M(r[2]), (double)M(r[5]));
                ch.AutresFactures.Add(r[0] as string ?? "");
            }
        }

        // Les factures de la période liées à des encaissements d'avant (:364-460) : le client de l'article est celui de la ventilation, la facture
        // n'est pas déjà prise.
        var prises = ch.FactDivers.Select(f => f.Numero).ToHashSet(StringComparer.Ordinal);
        foreach (var r in await LireAsync("""
            SELECT d.DMND_ID_AFFRE, SUM(a.ARTUT_MONTANT_INPI), SUM(a.ARTUT_MONTANT_BODACC), SUM(a.ARTUT_MONTANT_AUTRE), f.FACTU_DATE_CREATION,
                   f.FACTU_DATE_COMPTABILISATION, ISNULL(f.FACTU_MONTANT_TTC, 0), ISNULL(f.FACTU_MONTANT_TVA, 0), f.FACTU_NUMERO_FACTURE, MAX(a.ARTUT_TAUX_TVA),
                   d.DMND_ETAT_DEMANDE, a.ARTUT_ID_CLIEN, v.VENTI_ID_CLIEN
            FROM v2.ARTICLE_UTILISE AS a INNER JOIN v2.FACTURE AS f ON a.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE
            INNER JOIN rec.Client AS c ON c.Id = a.ARTUT_ID_CLIEN INNER JOIN v2.VENTILATION AS v ON a.ARTUT_ID_AFFRE = v.VENTI_ID_AFFRE
            INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
            WHERE a.ARTUT_DATE_TVA IS NULL AND f.FACTU_DATE_CREATION > e.ENCMT_DATE_ENCAISSEMENT AND e.ENCMT_DATE_ENCAISSEMENT < @debut
              AND f.FACTU_DATE_CREATION BETWEEN @debut AND @fin AND c.Type IN ('D', 'I')
            GROUP BY d.DMND_ID_AFFRE, d.DMND_NUM_DEMANDE, d.DMND_ETAT_DEMANDE, f.FACTU_DATE_CREATION, f.FACTU_DATE_COMPTABILISATION, f.FACTU_MONTANT_TTC,
                     f.FACTU_MONTANT_TVA, f.FACTU_NUMERO_FACTURE, e.ENCMT_DATE_TVA, e.ENCMT_MONTANT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_MODE_PAIEMENT,
                     e.ENCMT_DESIGNATION_PAYEUR, v.VENTI_MONTANT, v.VENTI_ID_CLIEN, a.ARTUT_ID_CLIEN, f.FACTU_ID_CLIEN
            ORDER BY f.FACTU_DATE_CREATION, d.DMND_NUM_DEMANDE, f.FACTU_NUMERO_FACTURE
            """, new SqlParameter("@debut", Debut(debut)), new SqlParameter("@fin", finFacture)))
        {
            var etat = (r[10] as string ?? "").Trim();
            if (etat is "Q" or "A" || r[11] is DBNull || r[12] is DBNull
                || Convert.ToInt64(r[11], CultureInfo.InvariantCulture) != Convert.ToInt64(r[12], CultureInfo.InvariantCulture)) continue;
            var numero = r[8] as string ?? "";
            if (!prises.Add(numero)) continue;
            ch.FactDivers.Add(FactureLue(r, Convert.ToString(r[0], CultureInfo.InvariantCulture) ?? "", true));
        }
        // Les autres taux de ces factures (:462-505), hors celles déjà comptées.
        var autresDejaVues = ch.AutresFactures.ToHashSet(StringComparer.Ordinal);
        foreach (var r in await LireAsync(AutresTauxSql("""
            INNER JOIN rec.Client AS c ON c.Id = a.ARTUT_ID_CLIEN INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
            WHERE a.ARTUT_DATE_TVA IS NULL
              AND EXISTS (SELECT 1 FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT
                          WHERE f.FACTU_DATE_CREATION > e.ENCMT_DATE_ENCAISSEMENT AND e.ENCMT_DATE_ENCAISSEMENT < @debut AND v.VENTI_ID_AFFRE = a.ARTUT_ID_AFFRE)
              AND f.FACTU_DATE_CREATION BETWEEN @debut AND @fin AND c.Type IN ('D', 'I')
            """), new SqlParameter("@debut", Debut(debut)), new SqlParameter("@fin", finFacture), new SqlParameter("@principal", TauxPrincipal)))
        {
            var numero = r[0] as string ?? "";
            if (autresDejaVues.Contains(numero)) continue;
            Autre(TauxTexte(r[1]), (double)M(r[2]), (double)M(r[5]));
            ch.AutresFactures.Add(numero);
        }

        // Charger_ClientCompte (:688-730) : les encaissements des clients en compte (hors comptes en 8 et groupe IN), hors PV.
        foreach (var r in await LireAsync("""
            SELECT c.Abrege, c.Id, v.VENTI_MONTANT, e.ENCMT_MONTANT, e.ENCMT_ORIGINE, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_ID_ENCMT, e.ENCMT_DATE_COMPTABILISATION
            FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN
            WHERE c.Type = 'C' AND e.ENCMT_MODE_PAIEMENT <> 'PV' AND c.NumeroCompte NOT LIKE '8%' AND ISNULL(c.Groupe, '') <> 'IN'
              AND e.ENCMT_DATE_TVA IS NULL AND e.ENCMT_DATE_ENCAISSEMENT BETWEEN @du AND @au
            ORDER BY c.Abrege, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_ID_ENCMT, v.VENTI_ID_VENTI
            """, new SqlParameter("@du", Debut(debut)), new SqlParameter("@au", Fin(fin))))
            ch.Compte.Add(new Encaissement
            {
                Compte = r[0] as string ?? "", Affaire = Convert.ToInt64(r[1], CultureInfo.InvariantCulture),
                MontantVentil = (double)decimal.Round(M(r[2]), 2), Montant = (double)decimal.Round(M(r[3]), 2), Origine = r[4] as string ?? "",
                Date = ((DateTime)r[5]).Date, Id = Convert.ToInt32(r[6], CultureInfo.InvariantCulture), DateCompta = r[7] as DateTime?,
            });
        if (!ch.EncaisCompte) return ch;
        var clients = string.Join(",", ch.Compte.Select(e => e.Affaire).Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var debutMois = new DateTime(debut.Year, debut.Month, 1);
        // Les clients encaissés plus tôt dans le mois : leurs factures sont déjà prises (:758-786).
        var exclus = (await LireAsync("""
            SELECT DISTINCT c.Abrege FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
            INNER JOIN rec.Client AS c ON v.VENTI_ID_CLIEN = c.Id
            WHERE e.ENCMT_DATE_ENCAISSEMENT >= @debutMois AND e.ENCMT_DATE_ENCAISSEMENT < @debut
            """, new SqlParameter("@debutMois", debutMois), new SqlParameter("@debut", Debut(debut)))).Select(r => r[0] as string ?? "").ToHashSet(StringComparer.Ordinal);
        // Les factures d'avant le mois (le greffe 3902 : du mois aussi, :746-752).
        var clauseDate = greffe3902 ? " AND YEAR(f.FACTU_DATE_CREATION) * 100 + MONTH(f.FACTU_DATE_CREATION) <= @annee * 100 + @mois "
                                    : " AND f.FACTU_DATE_CREATION < @debutMois ";
        foreach (var r in await LireAsync($"""
            SELECT c.Abrege, SUM(a.ARTUT_MONTANT_INPI), SUM(a.ARTUT_MONTANT_BODACC), SUM(a.ARTUT_MONTANT_AUTRE), f.FACTU_DATE_CREATION,
                   f.FACTU_DATE_COMPTABILISATION, ISNULL(f.FACTU_MONTANT_TTC, 0), ISNULL(f.FACTU_MONTANT_TVA, 0), f.FACTU_NUMERO_FACTURE, MAX(a.ARTUT_TAUX_TVA)
            FROM v2.ARTICLE_UTILISE AS a INNER JOIN v2.FACTURE AS f ON a.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE
            INNER JOIN rec.Client AS c ON c.Id = a.ARTUT_ID_CLIEN INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = a.ARTUT_NUM_DEMANDE
            WHERE c.Id IN ({clients}){clauseDate}AND d.DMND_ETAT_DEMANDE NOT IN ('Q', 'A') AND a.ARTUT_DATE_TVA IS NULL
            GROUP BY d.DMND_ID_AFFRE, d.DMND_NUM_DEMANDE, f.FACTU_DATE_CREATION, f.FACTU_DATE_COMPTABILISATION, c.NumeroCompte, c.Abrege, f.FACTU_ID_CLIEN,
                     ISNULL(f.FACTU_MONTANT_TTC, 0), ISNULL(f.FACTU_MONTANT_TVA, 0), f.FACTU_NUMERO_FACTURE, c.EstComptePc
            ORDER BY c.Abrege, f.FACTU_DATE_CREATION, f.FACTU_NUMERO_FACTURE
            """, new SqlParameter("@debutMois", debutMois), new SqlParameter("@annee", debut.Year), new SqlParameter("@mois", debut.Month)))
        {
            var abrege = r[0] as string ?? "";
            if (exclus.Contains(abrege)) continue;
            var f = FactureLue(r, "", false);
            f.Compte = abrege;
            ch.FactCompte.Add(f);
        }
        foreach (var r in await LireAsync($"""
            SELECT a.ARTUT_NUMERO_FACTURE, a.ARTUT_TAUX_TVA, SUM(a.ARTUT_MONTANT_TTC), SUM(a.ARTUT_MONTANT_BODACC), SUM(a.ARTUT_MONTANT_INPI),
                   SUM(a.ARTUT_MONTANT_AUTRE), c.Abrege
            FROM v2.ARTICLE_UTILISE AS a INNER JOIN v2.FACTURE AS f ON a.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE
            INNER JOIN rec.Client AS c ON c.Id = a.ARTUT_ID_CLIEN INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = a.ARTUT_NUM_DEMANDE
            WHERE c.Id IN ({clients}){clauseDate}AND d.DMND_ETAT_DEMANDE NOT IN ('Q', 'A') AND a.ARTUT_DATE_TVA IS NULL
              AND a.ARTUT_TAUX_TVA NOT IN (@principal, 19.6, 18.6, 20.6)
              AND (a.ARTUT_MONTANT_TTC <> 0 OR a.ARTUT_MONTANT_BODACC <> 0 OR a.ARTUT_MONTANT_INPI <> 0 OR a.ARTUT_MONTANT_AUTRE <> 0) AND a.ARTUT_PRIX_UHT <> 0
            GROUP BY a.ARTUT_NUMERO_FACTURE, a.ARTUT_TAUX_TVA, c.Abrege
            ORDER BY a.ARTUT_NUMERO_FACTURE, a.ARTUT_TAUX_TVA
            """, new SqlParameter("@debutMois", debutMois), new SqlParameter("@annee", debut.Year), new SqlParameter("@mois", debut.Month),
            new SqlParameter("@principal", TauxPrincipal)))
        {
            if (exclus.Contains(r[6] as string ?? "")) continue;
            Autre(TauxTexte(r[1]), (double)M(r[2]), (double)M(r[5]));
            ch.AutresFactures.Add(r[0] as string ?? "");
        }
        return ch;
    }

    /// <summary>Les articles d'un autre taux que le principal et 18,6, 19,6, 20,6, par facture et par taux (:344-357, :486-494).</summary>
    private static string AutresTauxSql(string jointuresEtFiltres) => $"""
        SELECT a.ARTUT_NUMERO_FACTURE, a.ARTUT_TAUX_TVA, SUM(a.ARTUT_MONTANT_TTC), SUM(a.ARTUT_MONTANT_BODACC), SUM(a.ARTUT_MONTANT_INPI), SUM(a.ARTUT_MONTANT_AUTRE)
        FROM v2.ARTICLE_UTILISE AS a INNER JOIN v2.FACTURE AS f ON a.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE
        {jointuresEtFiltres}
          AND a.ARTUT_TAUX_TVA NOT IN (@principal, 19.6, 18.6, 20.6)
          AND (a.ARTUT_MONTANT_TTC <> 0 OR a.ARTUT_MONTANT_BODACC <> 0 OR a.ARTUT_MONTANT_INPI <> 0 OR a.ARTUT_MONTANT_AUTRE <> 0) AND a.ARTUT_PRIX_UHT <> 0
        GROUP BY a.ARTUT_NUMERO_FACTURE, a.ARTUT_TAUX_TVA
        ORDER BY a.ARTUT_NUMERO_FACTURE, a.ARTUT_TAUX_TVA
        """;

    /// <summary>Une facture lue (colonnes 1 à 9 des requêtes de factures) : émoluments = TTC − TVA − INPI − BODACC − autres, en décimal (Currency de VB).</summary>
    private Facture FactureLue(object[] r, string affaire, bool anterieure)
    {
        var inpi = M(r[1]); var bodacc = M(r[2]); var autre = M(r[3]); var ttc = M(r[6]); var tva = M(r[7]);
        return new Facture
        {
            Affaire = affaire, Inpi = (double)inpi, Bodacc = (double)bodacc, Debours = (double)autre, Date = (DateTime)r[4], DateCompta = r[5] as DateTime?,
            Emol = (double)(ttc - tva - inpi - bodacc - autre), TvaEmol = (double)tva, Numero = r[8] as string ?? "", Taux = TauxFacture(r[9]),
            EncaisAnte = anterieure, Vide = false,
        };
    }

    /// <summary>verifsicompta (FrmEditionTVA.frm:790-835) : le premier encaissement ou la première facture non comptabilisés ; null si tout l'est.</summary>
    internal static string? NonComptabilise(Chargement ch)
    {
        static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        if (ch.EncaisDivers)
        {
            if (ch.Divers.FirstOrDefault(e => e.DateCompta is null) is { } e)
                return $"Au moins un encaissement de la période n'a pas été comptabilisé. Veuillez comptabiliser la journée du {Jour(e.Date)}.";
            if (ch.FactDivers.Skip(1).FirstOrDefault(f => f.DateCompta is null && f.Affaire.Length > 0) is { } f)
                return $"Au moins une facture de la période n'a pas été comptabilisée. Veuillez comptabiliser la journée du {Jour(f.Date)}.";
        }
        // TabFactCpt n'a pas d'affaire (Charger_ClientCompte ne la remplit pas) : RIG v2 n'y refuse donc aucune facture.
        if (ch.EncaisCompte && ch.Compte.FirstOrDefault(e => e.DateCompta is null) is { } c)
            return $"Au moins un encaissement de la période n'a pas été comptabilisé. Veuillez comptabiliser la journée du {Jour(c.Date)}.";
        return null;
    }

    private sealed class Cumuls { public double C186, C196, C206, C20; }

    private sealed record Segment(double MontantAAffecter, double C186, double C196, double C206);

    /// <summary>m_CumulLigne_Pure (:4333-4387) : la ligne de facture cumulée à son taux (Montant(2..5, taux)) et l'émolument arrondi au cumul du segment.</summary>
    private void CumulLigne(Facture f, double[,] m, Cumuls c)
    {
        var mtEmol = f.TvaEmol != 0 ? f.Emol + f.TvaEmol : 0;
        var mtDeb = (f.TvaEmol == 0 ? f.Emol : 0) + f.Debours;
        int r;
        if (f.Taux == 18.6) { c.C186 += Arrondi(mtEmol); r = 1; }
        else if (f.Taux == 19.6) { c.C196 += Arrondi(mtEmol); r = 2; }
        else if (f.Taux == 20.6) { c.C206 += Arrondi(mtEmol); r = 3; }
        else { c.C20 += Arrondi(mtEmol); r = 4; }
        m[2, r] += mtEmol; m[3, r] += f.Bodacc; m[4, r] += f.Inpi; m[5, r] += mtDeb;
    }

    /// <summary>AffecteCumulSegment (:3840-3888) : la recette du segment affectée aux émoluments 18,6, puis 20,6, puis 19,6, le reste au taux principal.</summary>
    private static void Affecter(Segment s, double[,] m)
    {
        var reste = s.MontantAAffecter;
        if (reste > 0)
        {
            foreach (var (cumul, r) in new[] { (s.C186, 1), (s.C206, 3), (s.C196, 2) })
            {
                if (cumul <= 0) continue;
                if (cumul > reste) { m[1, r] += reste; reste = 0; }
                else { m[1, r] += cumul; reste -= cumul; }
            }
        }
        m[1, 4] += reste;
    }

    /// <summary>Le taux de TVA du greffe d'une notification (ENCMT_ORIGINE « NTF », EdTVAClientDivers :2622-2640) ; null sans notification lue.</summary>
    private async Task<object?> TauxNotificationAsync(int idEncaissement)
    {
        if (!notifications) return null;
        var lus = await LireAsync("""
            SELECT TOP (1) cg.R_CODEGREFFE_TAUX_TVA FROM v2.ENCAISSEMENT AS e INNER JOIN v2.NOTIFICATION_RCS_XML AS n ON n.NTFXML_ID_ENCMT = e.ENCMT_ID_ENCMT
            INNER JOIN v2.CODE_GREFFE AS cg ON n.NTFXML_CODE_GREFFE = cg.R_CODEGREFFE_VALEUR WHERE e.ENCMT_ORIGINE = 'NTF' AND e.ENCMT_ID_ENCMT = @id
            """, new SqlParameter("@id", idEncaissement));
        return lus.Count == 0 ? null : lus[0][0];
    }

    /// <summary>EstPremierDansCompte (:2267-2307) : le client n'a pas, plus tôt dans le mois, plus d'encaissements que ce jour n'en porte moins un.</summary>
    private async Task<bool> EstPremierDansCompteAsync(Chargement ch, string compte, DateTime jour)
    {
        var avant = Convert.ToInt32((await LireAsync("""
            SELECT COUNT(*) FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT
            INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN
            WHERE e.ENCMT_DATE_ENCAISSEMENT < @jour AND MONTH(e.ENCMT_DATE_ENCAISSEMENT) = @m AND YEAR(e.ENCMT_DATE_ENCAISSEMENT) = @a AND c.Abrege = @c
            """, new SqlParameter("@jour", jour.Date), new SqlParameter("@m", jour.Month), new SqlParameter("@a", jour.Year), new SqlParameter("@c", compte)))[0][0],
            CultureInfo.InvariantCulture);
        var compteur = ch.Compte.Count(e => e.Compte == compte);
        return !(avant > 0 && compteur - 1 < avant);
    }

    /// <summary>Un jour de CmdImpMois_Click (:1495-1588) : Montant(recette, émoluments, BODACC, INPI, débours ; 18,6, 19,6, 20,6, principal).</summary>
    internal async Task<double[,]> JourAsync(Chargement ch, DateTime jour, AutresTaux autresJour, AutresTaux autresMois)
    {
        var m = new double[6, 5];
        var segments = new List<Segment>();
        // EdTVAClientDivers (:2541-2735) et EdFactClientDivers (:2930-3067), par affaire.
        if (ch.EncaisDivers)
        {
            var dernier = 0;
            var borne = 0;
            void FacturesAffaire(string affaire, Cumuls c)
            {
                if (borne == 0) borne = ch.FactDivers.Count - 1;
                if (dernier == 0) dernier = 1;
                var trouve = false;
                for (var j = dernier; j <= borne; j++)
                {
                    var f = ch.FactDivers[j];
                    if (affaire == f.Affaire && !f.EncaisAnte)
                    {
                        trouve = true;
                        dernier = j;
                        CumulLigne(f, m, c);
                        f.Affiche = true;
                    }
                    if (affaire != f.Affaire && trouve) break;
                    if (f.Affaire.Length > 0 && (long.Parse(f.Affaire, CultureInfo.InvariantCulture) > long.Parse(affaire, CultureInfo.InvariantCulture) || f.EncaisAnte)) break;
                }
            }
            var enCours = "";
            var cumulTtc = 0d;
            foreach (var e in ch.Divers)
            {
                var affaire = e.Affaire.ToString(CultureInfo.InvariantCulture);
                if (enCours.Length > 0 && enCours != affaire)
                {
                    var c = new Cumuls();
                    FacturesAffaire(enCours, c); // EstPremierDansDivers rend toujours vrai (:2500-2501)
                    segments.Add(new Segment(cumulTtc, c.C186, c.C196, c.C206));
                    cumulTtc = 0;
                }
                await NotificationAsync(e, m, autresJour, autresMois);
                cumulTtc += e.MontantVentil;
                enCours = affaire;
            }
            var dernierCumul = new Cumuls();
            FacturesAffaire(enCours, dernierCumul);
            segments.Add(new Segment(cumulTtc, dernierCumul.C186, dernierCumul.C196, dernierCumul.C206));
        }
        // EdFactSansEncais (:3069-3201) : les factures encaissées avant la période, sans recette à affecter.
        var anterieures = new Cumuls();
        var trouveesAnterieures = false;
        foreach (var f in ch.FactDivers.Where(f => f.EncaisAnte))
        {
            CumulLigne(f, m, anterieures);
            f.Affiche = true;
            trouveesAnterieures = true;
        }
        // EdTVAClientCompte (:2309-2491) et EdFactClientCompte (:2796-2928), par client.
        if (ch.EncaisCompte)
        {
            void FacturesClient(string compte, Cumuls c)
            {
                var trouve = false;
                for (var j = 1; j < ch.FactCompte.Count; j++)
                {
                    var f = ch.FactCompte[j];
                    if (compte == f.Compte && !f.Affiche)
                    {
                        trouve = true;
                        CumulLigne(f, m, c);
                        f.Affiche = true;
                    }
                    if (compte != f.Compte && trouve) break;
                }
            }
            var sauve = "";
            var sauveDate = jour;
            var cumulTtc = 0d;
            foreach (var e in ch.Compte)
            {
                if (sauve.Length > 0 && sauve != e.Compte)
                {
                    var c = new Cumuls();
                    if (await EstPremierDansCompteAsync(ch, sauve, sauveDate)) FacturesClient(sauve, c);
                    segments.Add(new Segment(cumulTtc, c.C186, c.C196, c.C206));
                    cumulTtc = 0;
                }
                await NotificationAsync(e, m, autresJour, autresMois);
                cumulTtc += e.MontantVentil;
                sauve = e.Compte;
                sauveDate = e.Date;
            }
            var dernierCumul = new Cumuls();
            if (await EstPremierDansCompteAsync(ch, sauve, sauveDate)) FacturesClient(sauve, dernierCumul);
            segments.Add(new Segment(cumulTtc, dernierCumul.C186, dernierCumul.C196, dernierCumul.C206));
        }
        if (trouveesAnterieures) segments.Add(new Segment(0, anterieures.C186, anterieures.C196, anterieures.C206));
        // Synthèse (:3916-3934) : les autres taux du jour retirés du taux principal ; CalculCumul (:3789-3838).
        for (var i = 0; i < 6; i++)
            if (autresJour.Taux[i] >= 0)
            {
                m[1, 4] -= autresJour.Ttc[i];
                m[2, 4] -= autresJour.Ttc[i];
                m[5, 4] -= autresJour.Debours[i];
            }
        foreach (var s in segments) Affecter(s, m);
        return m;
    }

    /// <summary>Une notification (ENCMT_ORIGINE « NTF ») : sa recette est un débours au taux principal, et un autre taux si son greffe en a un autre.</summary>
    private async Task NotificationAsync(Encaissement e, double[,] m, AutresTaux autresJour, AutresTaux autresMois)
    {
        if (e.Origine != "NTF") return;
        m[5, 4] += e.MontantVentil;
        if (await TauxNotificationAsync(e.Id) is { } lu and not DBNull && (double)Convert.ToSingle(lu, CultureInfo.InvariantCulture) != TauxPrincipal)
        {
            var taux = TauxTexte(lu);
            autresJour.Ajouter(taux, e.MontantVentil, e.MontantVentil);
            autresMois.Ajouter(taux, e.MontantVentil, e.MontantVentil);
        }
    }

    /// <summary>ARTUT_DATE_TVA et ENCMT_DATE_TVA au dernier jour du mois (:1591-1652, cmdValider_Click :1880-1937) : les encaissements chargés, les
    /// factures traitées (toutes, en validation) et celles d'un autre taux. Rend les encaissements touchés (la file NF525).</summary>
    internal async Task<List<int>> DaterAsync(Chargement ch, DateTime dateTva, bool toutes)
    {
        var encaissements = ch.Divers.Concat(ch.Compte).Select(e => e.Id).Distinct().ToList();
        var factures = ch.FactDivers.Skip(1).Concat(ch.FactCompte.Skip(1)).Where(f => !f.Vide && (toutes || f.Affiche)).Select(f => f.Numero)
                         .Concat(ch.AutresFactures).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        foreach (var lot in encaissements.Chunk(500))
            await geste.EcrireAsync($"UPDATE v2.ENCAISSEMENT SET ENCMT_DATE_TVA = @d WHERE ENCMT_ID_ENCMT IN ({string.Join(",", lot.Select(i => i.ToString(CultureInfo.InvariantCulture)))})",
                ct, new SqlParameter("@d", dateTva.Date));
        foreach (var lot in factures.Chunk(500))
        {
            var p = lot.Select((n, i) => new SqlParameter("@f" + i.ToString(CultureInfo.InvariantCulture), n)).ToList();
            p.Add(new SqlParameter("@d", dateTva.Date));
            await geste.EcrireAsync($"UPDATE v2.ARTICLE_UTILISE SET ARTUT_DATE_TVA = @d WHERE ARTUT_NUMERO_FACTURE IN ({string.Join(",", p.Take(lot.Length).Select(x => x.ParameterName))})",
                ct, [.. p]);
        }
        await SignatureNf525V2.EncaissementsModifiesAsync(geste, encaissements, ct);
        return encaissements;
    }

    /// <summary>Les dates de TVA du dernier jour du mois remises à NULL (CmdImpMois_Click :1352-1358, cmdValider_Click :1794-1801).</summary>
    internal async Task EffacerDatesAsync(DateTime mois)
    {
        var fin = DernierJour(mois);
        await geste.EcrireAsync("UPDATE v2.ARTICLE_UTILISE SET ARTUT_DATE_TVA = NULL WHERE ARTUT_DATE_TVA = @d", ct, new SqlParameter("@d", fin));
        await geste.EcrireAsync("UPDATE v2.ENCAISSEMENT SET ENCMT_DATE_TVA = NULL WHERE ENCMT_DATE_TVA = @d", ct, new SqlParameter("@d", fin));
    }

    /// <summary>Le mois entier, jour par jour (CmdImpMois_Click), puis SynthèseMensuelle : les lignes « Tmmaaaa<n> » écrites, les résultats par taux et la
    /// synthèse du classeur. Refus : verifsicompta, au mot près.</summary>
    internal async Task<(List<Resultat>? Resultats, List<LigneSynthese> Synthese, string? Refus)> MoisAsync(DateTime mois)
    {
        var fin = DernierJour(mois);
        var cumul = new double[32, 6, 5];
        var autresJours = new AutresTaux[32];
        var autresMois = new AutresTaux();
        for (var d = 1; d <= fin.Day; d++)
        {
            var jour = new DateTime(mois.Year, mois.Month, d);
            autresJours[d] = new AutresTaux();
            var ch = await ChargerAsync(jour, jour, autresJours[d], autresMois);
            if (NonComptabilise(ch) is { } refus) return (null, [], refus);
            var m = await JourAsync(ch, jour, autresJours[d], autresMois);
            for (var k = 1; k <= 5; k++) for (var j = 1; j <= 4; j++) cumul[d, k, j] += m[k, j];
            await DaterAsync(ch, fin, false);
        }
        var (resultats, synthese) = Synthese(mois, cumul, autresJours, autresMois);
        // SynthèseMensuelle (:3713-3726) : les lignes du mois remplacées, une par taux.
        await geste.EcrireAsync("DELETE FROM v2.PARAMETRE_FACTURATION WHERE PMFCT_IDENTIFIANT LIKE @t", ct, new SqlParameter("@t", $"T{mois:MMyyyy}%"));
        for (var i = 0; i < resultats.Count; i++)
            await geste.InsererAsync("v2.PARAMETRE_FACTURATION", "PMFCT_ID_PMFCT", new Dictionary<string, object?>
            {
                ["PMFCT_IDENTIFIANT"] = $"T{mois:MMyyyy}{i + 1}", ["PMFCT_LIBELLE"] = "Récap TVA", ["PMFCT_DATE_MISE_A_JOUR"] = geste.Maintenant.Date,
                ["PMFCT_VALEUR"] = Valeur(resultats[i]),
            }, ct);
        return (resultats, synthese, null);
    }

    /// <summary>SynthèseMensuelle (:3301-3480) : chaque jour non vide, ses taux (18,6, 19,6, 20,6, principal, puis les autres du jour) arrondis au centime et
    /// cumulés dans RecapMois par taux (le premier vu prend la place suivante) ; rend 4 + le nombre d'autres taux du mois lignes, comme RIG v2.</summary>
    internal (List<Resultat> Resultats, List<LigneSynthese> Synthese) Synthese(DateTime mois, double[,,] cumul, AutresTaux[] autresJours, AutresTaux autresMois)
    {
        var recap = new double[10, 7];
        for (var j = 1; j <= 9; j++) recap[j, 0] = -1;
        var lignes = new List<LigneSynthese>();
        var fin = DernierJour(mois);
        for (var k = 1; k <= fin.Day; k++)
        {
            var vide = true;
            for (var i = 1; i <= 4; i++) for (var r = 1; r <= 5; r++) if (cumul[k, r, i] != 0) vide = false;
            if (autresJours[k].Nombre > 0) vide = false;
            if (vide) continue;
            var jourLignes = new List<(double Taux, double[] Cols)>();
            var diviseurs = new[] { 1.186, 1.196, 1.206, TauxPrincipalCalcul };
            var taux = new[] { 18.6, 19.6, 20.6, TauxPrincipal };
            for (var i = 0; i < 4; i++)
            {
                var c = new double[8];
                c[3] = cumul[k, 1, i + 1]; c[4] = cumul[k, 2, i + 1]; c[5] = cumul[k, 3, i + 1]; c[6] = cumul[k, 4, i + 1]; c[7] = cumul[k, 5, i + 1];
                var b = c[3] - (c[5] + c[6] + c[7]);
                c[2] = b - b / diviseurs[i];
                jourLignes.Add((taux[i], c));
            }
            for (var i = 0; i < 6; i++)
            {
                if (autresJours[k].Taux[i] < 0) continue;
                var c = new double[8];
                c[3] = autresJours[k].Ttc[i]; c[4] = autresJours[k].Ttc[i]; c[7] = autresJours[k].Debours[i];
                var b = c[3] - (c[5] + c[6] + c[7]);
                c[2] = b - b / (1 + autresJours[k].Taux[i] / 100);
                jourLignes.Add((autresJours[k].Taux[i], c));
            }
            foreach (var (t, c) in jourLignes)
            {
                for (var j = 1; j <= 9; j++)
                {
                    if (recap[j, 0] == t || recap[j, 0] == -1)
                    {
                        recap[j, 0] = t;
                        for (var col = 1; col <= 6; col++) recap[j, col] += Arrondi(c[col + 1]);
                        break;
                    }
                }
                if (c.Skip(2).Any(v => v != 0)) lignes.Add(new LigneSynthese(new DateTime(mois.Year, mois.Month, k), t, c[2], c[3], c[4], c[5], c[6], c[7]));
            }
        }
        var n = 4 + autresMois.Nombre;
        var resultats = new List<Resultat>();
        for (var i = 1; i <= n && i <= 9; i++)
            resultats.Add(new Resultat(recap[i, 0], recap[i, 1], recap[i, 2], recap[i, 3], recap[i, 4], recap[i, 5], recap[i, 6]));
        lignes.AddRange(resultats.Where(r => r.Taux >= 0).Select(r => new LigneSynthese(null, r.Taux, r.MtTva, r.RecetteTtc, r.EmolTtc, r.Bodacc, r.Inpi, r.Debours)));
        return (resultats, lignes);
    }

    /// <summary>La valeur d'une ligne « Tmmaaaa<n> » : Str() de VB (un blanc devant un nombre positif, « .5 » sans zéro, 15 chiffres significatifs).</summary>
    internal static string Valeur(Resultat r) => string.Join("/", new[] { r.MtTva, r.RecetteTtc, r.EmolTtc, r.Bodacc, r.Inpi, r.Debours, r.Taux }.Select(Str));

    internal static string Str(double v)
    {
        var t = Math.Abs(v).ToString("G15", CultureInfo.InvariantCulture);
        if (t.StartsWith("0.", StringComparison.Ordinal)) t = t[1..];
        return (v < 0 ? "-" : " ") + t;
    }

    /// <summary>RecupResultatTVA (ModGestionTva.bas:936-1018) : les résultats du mois ; « Validée » écartée, et tout le mois s'il est validé et
    /// <paramref name="avecValide"/> faux. Les lignes 1 à 4 sont les taux 18,6, 19,6, 20,6 et principal ; les autres portent leur taux.</summary>
    internal async Task<List<Resultat>> ResultatsAsync(DateTime mois, bool avecValide)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.PARAMETRE_FACTURATION", ct)) return [];
        var t = $"T{mois:MMyyyy}%";
        var lus = await LireAsync($"""
            SELECT PMFCT_IDENTIFIANT, PMFCT_VALEUR FROM v2.PARAMETRE_FACTURATION WHERE PMFCT_IDENTIFIANT LIKE @t
            {(avecValide ? "" : "AND NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_FACTURATION WHERE PMFCT_IDENTIFIANT LIKE @t AND PMFCT_VALEUR = 'Validée')")}
            ORDER BY PMFCT_IDENTIFIANT
            """, new SqlParameter("@t", t));
        var res = new List<Resultat>();
        foreach (var l in lus)
        {
            var valeur = l[1] as string ?? "";
            if (valeur == "Validée") continue;
            var p = valeur.Split('/').Select(x => double.TryParse(x.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0).ToArray();
            if (p.Length < 6) continue;
            var fin = (l[0] as string ?? "").Trim() is { Length: > 0 } id ? id[^1] : ' ';
            var taux = fin switch { '1' => 18.6, '2' => 19.6, '3' => 20.6, '4' => TauxPrincipal, _ => p.Length > 6 ? p[6] : -1 };
            res.Add(new Resultat(taux, p[0], p[1], p[2], p[3], p[4], p[5]));
        }
        return res;
    }
}

/// <summary>« Édition de TVA » (PROC_JTVA) : le brouillon du mois (« Visualiser ») et sa validation (« Valider la période »), voir l'en-tête.</summary>
internal sealed class EcrivainTvaMensuelle : IEcrivainEcran
{
    public string Procedure => "PROC_JTVA";
    public string Ecran => "Édition de TVA";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser", Valider = "Valider la période";
    internal const string ParamReprendre = "Reprendre le brouillon", ParamPrecedente = "Malgré la période précédente non validée",
                          ParamRegularisations = "Régularisations REG saisies", ParamAnomalies = "Malgré les comptes en 8 ou non assujettis",
                          ParamPayer = "Payer la TVA due";

    private static bool Coche(GesteEnCours geste, string cle) => CriteresConsultation.OuiNon(DemandeClotureeV2.Saisi(geste, cle)) == true;

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var definitif = geste.Demande.Nom == Valider;
        if (geste.Demande.Nom is not (null or Visualiser or Valider))
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de l'édition de TVA : {Visualiser}, {Valider}.");
        var moisSaisi = DemandeClotureeV2.Saisi(geste, LecteurTvaMensuelle.ParamMois);
        if (moisSaisi is { Length: > 0 } && LectureTva.MoisSaisi(moisSaisi) is null)
            return IssueGeste.Refuser(new ChampEnErreur(LecteurTvaMensuelle.ParamMois, "Le mois se saisit « mm/aaaa » (12/2026) ou par une date du mois."));
        var lecture = new LectureTva((sql, p) => geste.LireAsync(sql, ct, p));
        var mois = LectureTva.MoisSaisi(moisSaisi) ?? await lecture.MoisParDefautAsync(geste.Maintenant);
        var moisLong = mois.ToString("MMMM yyyy", ComptaGenerale.Francais);
        var fin = CalculTvaV2.DernierJour(mois);
        ChampEnErreur Rouge(string cle, string message) => new(cle, message);
        // PeriodeValidee (FrmEditionTVA.frm:1723-1750) : « La période est validée, vous ne pouvez plus rééditer de bordereau! » ; en validation,
        // « Cette période est déjà validée! » (:1771-1775).
        if (await lecture.ValideeAsync(mois))
            return IssueGeste.Refuser(Rouge(LecteurTvaMensuelle.ParamMois, definitif ? "Cette période est déjà validée!" : "La période est validée, vous ne pouvez plus rééditer de bordereau!"));
        var treso = await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_COMPTA_TRESO_USED", ct) is { } tr && Convert.ToBoolean(tr, CultureInfo.InvariantCulture);
        var typeCompta = await lecture.ParametreAsync("GRPAR_COMPTA_TYPE_COMPTA");
        var progCompta = await PiecesComptablesV2.TypeComptaAsync(geste, ct);
        ComptaGenerale.Exercice? exercice = null;
        if (treso)
        {
            // m_ImprTVA (:2588-2607) : les régularisations REG du mois ne passent pas seules en comptabilité.
            await using (var r = await geste.LireAsync("""
                SELECT COUNT(*) FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
                INNER JOIN v2.MODE_PAIEMENT AS mp ON e.ENCMT_MODE_PAIEMENT = mp.R_MODEPAIEME_VALEUR
                WHERE e.ENCMT_DATE_ENCAISSEMENT <= @fin AND mp.R_MODEPAIEME_VALEUR = 'REG' AND ISNULL(mp.R_MODEPAIEME_TYPE, '') <> 'RBT' AND e.ENCMT_DATE_ENCAISSEMENT >= @debut
                """, ct, new SqlParameter("@fin", fin), new SqlParameter("@debut", mois)))
                if (await r.ReadAsync(ct) && r.GetInt32(0) > 0 && !Coche(geste, ParamRegularisations))
                    return IssueGeste.Refuser(Rouge(ParamRegularisations,
                        "Nous détectons que des régularisations ont été passées sur le mois sélectionné. A la différence des autres modes de paiement, les 'REG' ne " +
                        "sont pas transférés automatiquement en comptabilité. Pour chacune des écritures REG de votre journal de régularisation, créez une pièce " +
                        "ventilant à la fois le compte 47199999 et le compte banque associé, puis cochez cette case."));
            if (progCompta != "SAGE")
            {
                exercice = (await ComptaGenerale.ExercicesAsync(geste, ct)).FirstOrDefault(e => e.Etat is ComptaGenerale.Ouvert or ComptaGenerale.PreCloture
                    && e.Ouverture.Date <= mois && mois <= (e.Cloture ?? DateTime.MaxValue).Date);
                if (exercice is null)
                    return IssueGeste.Refuser(Rouge(LecteurTvaMensuelle.ParamMois, "Aucun exercice ouvert ne correspond à la période choisie. Le traitement est interrompu."));
            }
            // Tous les encaissements de l'exercice jusqu'à la fin du mois remis et comptabilisés (:2633-2647).
            var problemes = new List<(int Mois, int Annee)>();
            await using (var r = await geste.LireAsync("""
                SELECT MONTH(e.ENCMT_DATE_ENCAISSEMENT), YEAR(e.ENCMT_DATE_ENCAISSEMENT) FROM v2.ENCAISSEMENT AS e
                INNER JOIN v2.MODE_PAIEMENT AS mp ON e.ENCMT_MODE_PAIEMENT = mp.R_MODEPAIEME_VALEUR
                WHERE e.ENCMT_DATE_ENCAISSEMENT BETWEEN @du AND @au
                  AND (e.ENCMT_DATE_COMPTABILISATION IS NULL OR (e.ENCMT_REMIS IS NULL AND e.ENCMT_MODE_PAIEMENT <> 'PV' AND mp.R_MODEPAIEME_VALEUR <> 'REG'))
                GROUP BY MONTH(e.ENCMT_DATE_ENCAISSEMENT), YEAR(e.ENCMT_DATE_ENCAISSEMENT)
                ORDER BY YEAR(e.ENCMT_DATE_ENCAISSEMENT), MONTH(e.ENCMT_DATE_ENCAISSEMENT)
                """, ct, new SqlParameter("@du", (exercice?.Ouverture ?? mois).Date), new SqlParameter("@au", fin.AddDays(1).AddSeconds(-1))))
                while (await r.ReadAsync(ct)) problemes.Add((r.GetInt32(0), r.GetInt32(1)));
            if (problemes.Count > 0)
                return IssueGeste.Refuser(Rouge(LecteurTvaMensuelle.ParamMois,
                    "Tous les encaissements depuis le début de l'exercice jusqu' à la fin du mois choisi doivent être remis en banque et comptabilisés. Ces conditions ne sont pas réunis sur " +
                    ListeMoisProbleme(problemes) + ".Le traitement en cours est annulé."));
            // Le paramétrage des comptes et journaux de la TVA (:2650-2690) : une SELARL ne ventile que la TVA.
            foreach (var c in Colonnes(typeCompta))
                if ((await lecture.ParametreAsync(c)).Length == 0)
                    return IssueGeste.Refuser($"Le paramètrage des comptes et journaux utilisés par la TVA est incomplet. La validation est interrompue. ({c} : à compléter dans « Paramètres du greffe ».)");
            if (progCompta != "SAGE")
                await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = '44551000' OR CCPTE_NUMERO_COMPTE = '44567000'", ct))
                    if (!await r.ReadAsync(ct) || r.GetInt32(0) != 2)
                        return IssueGeste.Refuser("Les comptes nécessaires à la TVA (44551000 : TVA à décaisser ou 44567000 : Crédit de TVA) n'existent pas tous. Le traitement en cours est annulé.");
        }

        var calcul = await CalculTvaV2.CreerAsync(geste, ct);
        // m_VerifSiResultatDispo (:3711-3733) : un brouillon déjà fait se reprend (« Reprendre le brouillon ») ou se refait.
        var brouillon = await calcul.ResultatsAsync(mois, false);
        var reprendre = brouillon.Count > 0 && Coche(geste, ParamReprendre);
        if (!treso && definitif) reprendre = true; // FrmEditionTVA seul valide le dernier brouillon, sans le refaire
        if (definitif && brouillon.Count == 0 && !treso)
            return IssueGeste.Refuser(Rouge(LecteurTvaMensuelle.ParamMois, "Il est impératif d'avoir édité au moins une fois l'état mensuel de Tva pour valider"));
        FichierGeste? classeur = null;
        var editions = new List<EditionGeste>();
        var traces = new List<TraceGeste>();
        var avertissements = new List<string>();
        if (!reprendre)
        {
            var issue = await CalculerAsync(geste, calcul, lecture, mois, treso, ct);
            if (issue is IssueGeste.Refus refusCalcul) return refusCalcul;
            if (issue is IssueGeste.Fait fait) { classeur = fait.Fichier; traces.AddRange(fait.Traces); }
        }
        var resultats = await calcul.ResultatsAsync(mois, false);
        var tvaGestion = resultats.Where(r => r.Taux >= 0).Sum(r => r.MtTva);
        var message = new List<string>();
        if (definitif)
        {
            var refus = await ValiderAsync(geste, calcul, lecture, mois, ct);
            if (refus is not null) return refus;
            traces.Add(new TraceGeste("demande", $"la validation de la TVA de {moisLong}", $"T{mois:MMyyyy}9", "a valide", null, new { Mois = moisLong }));
            message.Add($"TVA de {moisLong} validée (« T{mois:MMyyyy}9 »)");
        }
        if (treso && progCompta != "SAGE")
        {
            var pieces = new List<string>();
            if (definitif)
            {
                // m_CreationPieceValidTVA (:3001-3156) : la ventilation des résultats du mois.
                var (refusVentil, piecesVentil) = await VentilationAsync(geste, resultats, typeCompta, exercice!, mois, lecture, ct);
                if (refusVentil is not null) return IssueGeste.Refuser(refusVentil);
                pieces.AddRange(piecesVentil);
            }
            // m_TVACrystal (:3233-3383) : l'état mensuel ; en brouillon, les résultats ajoutés aux comptes de TVA.
            var etat = await lecture.CalculerAsync(mois.ToString("MM/yyyy", CultureInfo.InvariantCulture), geste.Maintenant, ct);
            editions.Add(await EtatMensuelAsync(geste, etat, ct));
            // La TVA collectée et déductible (:2789-2833) ; en définitif, la pièce de solde et les lignes figées.
            var (collectee, deductible, refusSolde, pieceSolde) = await SoldeAsync(geste, exercice!, mois, typeCompta, definitif, resultats, lecture, ct);
            if (refusSolde is not null) return IssueGeste.Refuser(refusSolde);
            if (pieceSolde is not null) pieces.Add(pieceSolde);
            // m_TVAControleCrystal (:3385-3658) : pas en brouillon pour une SELARL (:2872-2874).
            if (typeCompta != "SELARL" || definitif)
                editions.Add(await ControleAsync(geste, mois, typeCompta, definitif, resultats, collectee, lecture, ct));
            message.Add($"TVA collectée {ComptaGenerale.Euros((decimal)collectee)}, déductible {ComptaGenerale.Euros((decimal)deductible)}, " +
                        (collectee - deductible >= 0 ? $"à décaisser {ComptaGenerale.Euros((decimal)(collectee - deductible))}" : $"crédit de TVA {ComptaGenerale.Euros((decimal)(deductible - collectee))}"));
            if (definitif)
            {
                if (collectee - deductible > 0)
                {
                    if (Coche(geste, ParamPayer))
                    {
                        var (paiement, alerte) = await PayerAsync(geste, collectee - deductible, mois, lecture, ct);
                        if (paiement.Refus is not null) return IssueGeste.Refuser(Rouge(ParamPayer, paiement.Refus));
                        pieces.Add(paiement.Piece!);
                        if (alerte is not null) avertissements.Add(alerte);
                    }
                    else avertissements.Add($"La TVA due ({Math.Round(collectee - deductible, 0, MidpointRounding.ToEven):# ### ##0} €) reste à payer : vous devrez saisir manuellement le paiement.");
                }
                else message.Add($"Vous bénéficiez d'un crédit de TVA de {ComptaGenerale.Euros((decimal)(deductible - collectee))}. Aucun paiement n'est requis");
            }
            if (pieces.Count > 0) message.Add("pièces " + string.Join(", ", pieces));
        }
        else if (!treso)
            message.Add($"TVA de la gestion commerciale {ComptaGenerale.Euros((decimal)tvaGestion)}");
        var titre = definitif ? $"TVA de {moisLong} validée" : $"Edition mensuelle : {moisLong}";
        var texte = (definitif ? "" : $"{titre} : ") + string.Join(" ; ", message) + "." +
                    (reprendre && !definitif ? " Les résultats du brouillon précédent sont repris." : "") +
                    (editions.Count > 0 ? $" {editions.Count} état{(editions.Count > 1 ? "s" : "")} dans la file des éditions." : "") +
                    (classeur is not null ? $" Classeur du brouillon enregistré sur le poste ({classeur.Nom})." : "") +
                    (avertissements.Count > 0 ? " " + string.Join(" ", avertissements) : "");
        traces.Add(new TraceGeste("demande", $"l'édition mensuelle de TVA de {moisLong}", $"T{mois:MMyyyy}", definitif ? "a valide" : "a cree", null,
            new { Mois = moisLong, Definitif = definitif, Repris = reprendre, Resultats = resultats.Select(r => new { r.Taux, r.MtTva, r.RecetteTtc }) }));
        return new IssueGeste.Fait(texte, [.. traces], [.. traces.Select(t => t.IdObjet ?? "")]) { Editions = [.. editions], Fichier = classeur, Avertissement = avertissements.Count > 0 };
    }

    private static string[] Colonnes(string typeCompta) => typeCompta == "SELARL"
        ? ["GRPAR_COMPTA_TVA_186", "GRPAR_COMPTA_TVA_196", "GRPAR_COMPTA_TVA_206", "GRPAR_COMPTA_TVA_20", "GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA",
           "GRPAR_COMPTA_COMPTE_BANQUE_PAIEMENT_TVA", "GRPAR_COMPTE_COLLECTIF_CLT", "GRPAR_COMPTA_TVA_ATTENTE"]
        : ["GRPAR_COMPTA_EMOL_HT_186", "GRPAR_COMPTA_EMOL_HT_196", "GRPAR_COMPTA_EMOL_HT_206", "GRPAR_COMPTA_EMOL_HT_20", "GRPAR_COMPTA_TVA_186",
           "GRPAR_COMPTA_TVA_196", "GRPAR_COMPTA_TVA_206", "GRPAR_COMPTA_TVA_20", "GRPAR_COMPTA_DEB_BODACC", "GRPAR_COMPTA_DEB_INPI",
           "GRPAR_COMPTA_DEB_AUTRE_EXO", "GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA", "GRPAR_COMPTA_COMPTE_BANQUE_PAIEMENT_TVA"];

    /// <summary>CmdImpMois_Click (:1326-1721) : ses contrôles, le mois calculé jour par jour, les lignes « Tmmaaaa<n> » et le classeur du brouillon.
    /// Rend un refus, ou un Fait portant le classeur.</summary>
    private static async Task<IssueGeste?> CalculerAsync(GesteEnCours geste, CalculTvaV2 calcul, LectureTva lecture, DateTime mois, bool treso, CancellationToken ct)
    {
        await calcul.EffacerDatesAsync(mois);
        // La période précédente non validée (:1361-1370).
        if (!await lecture.ValideeAsync(mois.AddMonths(-1)) && !Coche(geste, ParamPrecedente))
            return IssueGeste.Refuser(new ChampEnErreur(ParamPrecedente,
                $"La période précédente ({mois.AddMonths(-1).ToString("MMMM yyyy", ComptaGenerale.Francais)}) n'a pas été validée. Le résultat du calcul peut en être faussé. Cochez cette case pour le lancer quand même."));
        var suivant = mois.AddMonths(1);
        // Les factures et les encaissements de la période figés (:1373-1391).
        await using (var r = await geste.LireAsync("SELECT TOP (1) FACTU_NUMERO_FACTURE FROM v2.FACTURE WHERE FACTU_DATE_COMPTABILISATION IS NULL AND FACTU_DATE_CREATION < @s", ct,
                         new SqlParameter("@s", suivant)))
            if (await r.ReadAsync(ct)) return IssueGeste.Refuser(new ChampEnErreur(LecteurTvaMensuelle.ParamMois, "Toutes les factures de la période doivent être figées."));
        await using (var r = await geste.LireAsync("SELECT TOP (1) ENCMT_ID_ENCMT FROM v2.ENCAISSEMENT WHERE ENCMT_DATE_COMPTABILISATION IS NULL AND ENCMT_DATE_ENCAISSEMENT < @s", ct,
                         new SqlParameter("@s", suivant)))
            if (await r.ReadAsync(ct)) return IssueGeste.Refuser(new ChampEnErreur(LecteurTvaMensuelle.ParamMois, "Tous les encaissements de la période doivent être figées."));
        // Les comptes clients en 8 et les clients non assujettis (:1393-1437) : refusés en comptabilité de trésorerie, confirmés sinon.
        foreach (var (filtre, refusTreso, avertissement) in new[]
        {
            ("c.NumeroCompte LIKE '8%'", "Il existe un ou plusieurs encaissements sur des comptes clients commençant par 8. L'utilisation de ces comptes est incompatible avec l'utilisation de la compta de trésorerie.",
             "Il existe un ou plusieurs encaissements sur des comptes clients commençant par 8. Ce n'est pas normal."),
            ("c.AssujettiTva = 0", "Il existe un ou plusieurs encaissements sur des clients non assujettis à TVA. L'utilisation de ces clients est incompatible avec l'utilisation de la compta de trésorerie.",
             "Il existe un ou plusieurs encaissements sur des clients non assujettis à TVA. Ce n'est pas normal."),
        })
        {
            await using var r = await geste.LireAsync($"""
                SELECT TOP (1) 1 FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT INNER JOIN rec.Client AS c ON v.VENTI_ID_CLIEN = c.Id
                WHERE {filtre} AND e.ENCMT_DATE_ENCAISSEMENT BETWEEN @du AND @au
                """, ct, new SqlParameter("@du", mois), new SqlParameter("@au", suivant));
            if (!await r.ReadAsync(ct)) continue;
            if (treso) return IssueGeste.Refuser(new ChampEnErreur(LecteurTvaMensuelle.ParamMois, refusTreso + " Ce traitement est interrompu."));
            if (!Coche(geste, ParamAnomalies)) return IssueGeste.Refuser(new ChampEnErreur(ParamAnomalies, avertissement + " Cochez cette case pour confirmer le traitement."));
        }
        var (resultats, synthese, refus) = await calcul.MoisAsync(mois);
        if (refus is not null) return IssueGeste.Refuser(new ChampEnErreur(LecteurTvaMensuelle.ParamMois, refus));
        var ville = await VilleGreffeAsync(geste, ct);
        var titre = $"Relevé de T.V.A  ( Greffe de {ville} ) synthèse du mois de {mois.ToString("MMMM yyyy", ComptaGenerale.Francais)}";
        var lignes = synthese.Select(l => new object?[]
        {
            l.Jour is { } j ? $"Résultat du {j:dd/MM/yyyy}" : $"RESULTAT MENSUEL ({mois.ToString("MMMM", ComptaGenerale.Francais)})",
            l.Taux.ToString("0.##", ComptaGenerale.Francais), Math.Round(l.MtTva, 2), Math.Round(l.Recette, 2), Math.Round(l.Emol, 2), Math.Round(l.Bodacc, 2),
            Math.Round(l.Inpi, 2), Math.Round(l.Debours, 2), Math.Round(l.Recette - l.Emol - l.Bodacc - l.Inpi - l.Debours, 2),
        }).ToList();
        var octets = ClasseurExcel.Ecrire(titre, ["Période", "Taux de TVA", "Mt de TVA", "Recette TTC", "Emol. TTC facturé", "Bodacc", "INPI", "Débours", "Prov. non utilisées"], lignes);
        var nom = $"{(ville.Length > 0 ? ville : "Greffe")}{mois:MMyyyy}-brouillon.xlsx";
        return new IssueGeste.Fait("", [new TraceGeste("demande", $"le calcul de la TVA de {mois:MM/yyyy}", $"T{mois:MMyyyy}", "a cree", null,
            new { Resultats = resultats!.Select(r => CalculTvaV2.Valeur(r)) })], [])
        { Fichier = new FichierGeste(nom, Convert.ToBase64String(octets)) { EnBase64 = true } };
    }

    /// <summary>cmdValider_Click (FrmEditionTVA.frm:1752-1970) : les contrôles de la validation, le mois rechargé en entier, ses dates de TVA, « Validée ».</summary>
    private static async Task<IssueGeste?> ValiderAsync(GesteEnCours geste, CalculTvaV2 calcul, LectureTva lecture, DateTime mois, CancellationToken ct)
    {
        // DernierMois (:1776-1784) : la dernière période validée n'est pas le mois précédent.
        var dernier = await EcrivainPassageEnCompta.DerniereTvaValideeAsync(geste, ct);
        if (dernier is { } d && d.AddDays(1).Month != mois.Month && !Coche(geste, ParamPrecedente))
            return IssueGeste.Refuser(new ChampEnErreur(ParamPrecedente, "Une ou plusieurs période précédente n'ont pas été validées. Cochez cette case pour valider cette période quand même."));
        await calcul.EffacerDatesAsync(mois);
        if ((await calcul.ResultatsAsync(mois, true)).Count == 0)
            return IssueGeste.Refuser(new ChampEnErreur(LecteurTvaMensuelle.ParamMois, "Il est impératif d'avoir édité au moins une fois l'état mensuel de Tva pour valider"));
        // CmdCharger_Click (:619-788) : la période précédente, puis le mois entier et verifsicompta.
        if (!await lecture.ValideeAsync(mois.AddMonths(-1)) && !Coche(geste, ParamPrecedente))
            return IssueGeste.Refuser(new ChampEnErreur(ParamPrecedente,
                $"La période précédente ({mois.AddMonths(-1).ToString("MMMM yyyy", ComptaGenerale.Francais)}) n'a pas été validée. Le résultat du calcul peut en être faussé. Cochez cette case pour valider quand même."));
        var fin = CalculTvaV2.DernierJour(mois);
        var ch = await calcul.ChargerAsync(mois, fin, new CalculTvaV2.AutresTaux(), new CalculTvaV2.AutresTaux());
        if (CalculTvaV2.NonComptabilise(ch) is { } refus) return IssueGeste.Refuser(new ChampEnErreur(LecteurTvaMensuelle.ParamMois, refus));
        await calcul.DaterAsync(ch, fin, true);
        await geste.InsererAsync("v2.PARAMETRE_FACTURATION", "PMFCT_ID_PMFCT", new Dictionary<string, object?>
        {
            ["PMFCT_IDENTIFIANT"] = $"T{mois:MMyyyy}9", ["PMFCT_LIBELLE"] = "Récap TVA", ["PMFCT_DATE_MISE_A_JOUR"] = geste.Maintenant.Date, ["PMFCT_VALEUR"] = "Validée",
        }, ct);
        return null;
    }

    /// <summary>m_MouvementerCompte (frmComptaEdition.frm:3195-3231) : une ligne arrondie au centime, au sens dit (un montant négatif passe de l'autre côté),
    /// « Ventilation auto (<mois>) », la référence donnée, non modifiable ; rien pour zéro.</summary>
    private static void Mouvementer(List<PiecesComptablesV2.Ligne> piece, double montant, string compte, char sens, string reference, DateTime mois, DateTime date)
    {
        var m = (decimal)Math.Round(montant, 2, MidpointRounding.ToEven);
        if (m == 0) return;
        var auDebit = sens == 'D' ? m > 0 : m < 0;
        var libelle = $"Ventilation auto ({mois.ToString("MMMM", ComptaGenerale.Francais)})";
        piece.Add(new PiecesComptablesV2.Ligne(compte, auDebit ? Math.Abs(m) : 0, auDebit ? 0 : Math.Abs(m), libelle, reference, date.Date, false));
    }

    private static string Taux(double t) => t.ToString("0.##", ComptaGenerale.Francais);

    /// <summary>m_CreationPieceValidTVA (:3001-3156) : la ventilation des résultats du mois (une pièce ; deux pour une SELARL), équilibrée à 10 centimes près.</summary>
    private static async Task<(string? Refus, List<string> Pieces)> VentilationAsync(GesteEnCours geste, List<CalculTvaV2.Resultat> resultats, string typeCompta,
        ComptaGenerale.Exercice exercice, DateTime mois, LectureTva lecture, CancellationToken ct)
    {
        var moisRef = mois.ToString("MMMM yyyy", ComptaGenerale.Francais);
        var fin = CalculTvaV2.DernierJour(mois);
        var journal = await lecture.ParametreAsync("GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA");
        string P(string c) => c;
        var param = new Dictionary<string, string>();
        foreach (var c in new[] { "GRPAR_COMPTA_EMOL_HT_186", "GRPAR_COMPTA_EMOL_HT_196", "GRPAR_COMPTA_EMOL_HT_206", "GRPAR_COMPTA_EMOL_HT_20", "GRPAR_COMPTA_TVA_186",
                                  "GRPAR_COMPTA_TVA_196", "GRPAR_COMPTA_TVA_206", "GRPAR_COMPTA_TVA_20", "GRPAR_COMPTA_DEB_BODACC", "GRPAR_COMPTA_DEB_INPI",
                                  "GRPAR_COMPTA_DEB_AUTRE_EXO", "GRPAR_COMPTE_COLLECTIF_CLT", "GRPAR_COMPTA_TVA_ATTENTE" })
            param[P(c)] = await lecture.ParametreAsync(c);
        CalculTvaV2.Resultat R(int i) => resultats.Count > i ? resultats[i] : new CalculTvaV2.Resultat(0, 0, 0, 0, 0, 0, 0);
        var autres = resultats.Skip(4).Where(r => r.Taux > -1).ToList();
        // Les comptes des autres taux (RecupCompteTVA, ModGestionTva.bas:1020-1037).
        async Task<string> CompteTaux(double taux, string colonne)
        {
            await using var r = await geste.LireAsync($"SELECT TOP (1) {colonne} FROM v2.ARTICLE_TVA WHERE ARTTV_TAUX_TVA = @t AND (ARTTV_COMPTE IS NOT NULL OR ARTTV_COMPTE_EMOL IS NOT NULL)", ct,
                new SqlParameter("@t", taux));
            return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : "";
        }
        foreach (var a in autres)
        {
            if ((await CompteTaux(a.Taux, "ARTTV_COMPTE")).Length == 0 && a.Taux > 0) return ($"Compte de TVA associé au taux {Taux(a.Taux)} introuvable.", []);
            if ((await CompteTaux(a.Taux, "ARTTV_COMPTE_EMOL")).Length == 0) return ($"Compte d'émolument associé au taux {Taux(a.Taux)} introuvable.", []);
        }
        var taux = new[] { ("18,6", 1.186, "186"), ("19,6", 1.196, "196"), ("20,6", 1.206, "206"), ("20", 1.2, "20") };
        var pieces = new List<List<PiecesComptablesV2.Ligne>>();
        var piece = new List<PiecesComptablesV2.Ligne>();
        if (typeCompta == "SELARL")
        {
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).RecetteTtc, "47199999", 'D', $"Recette TVA à {taux[i].Item1}% ({moisRef})", mois, fin);
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).RecetteTtc, param["GRPAR_COMPTE_COLLECTIF_CLT"], 'C', $"Recette TVA à {taux[i].Item1}% ({moisRef})", mois, fin);
            foreach (var a in autres)
            {
                Mouvementer(piece, a.RecetteTtc, "47199999", 'D', $"Recette TVA à {Taux(a.Taux)}% ({moisRef})", mois, fin);
                Mouvementer(piece, a.RecetteTtc, param["GRPAR_COMPTE_COLLECTIF_CLT"], 'C', $"Recette TVA à {Taux(a.Taux)}% ({moisRef})", mois, fin);
            }
            pieces.Add(piece);
            piece = [];
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).MtTva, param["GRPAR_COMPTA_TVA_ATTENTE"], 'D', $"TVA à {taux[i].Item1}% ({moisRef})", mois, fin);
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).MtTva, param["GRPAR_COMPTA_TVA_" + taux[i].Item3], 'C', $"TVA à {taux[i].Item1}% ({moisRef})", mois, fin);
            foreach (var a in autres)
            {
                Mouvementer(piece, a.MtTva, param["GRPAR_COMPTA_TVA_ATTENTE"], 'D', $"TVA à {Taux(a.Taux)}% ({moisRef})", mois, fin);
                Mouvementer(piece, a.MtTva, await CompteTaux(a.Taux, "ARTTV_COMPTE"), 'C', $"TVA à {Taux(a.Taux)}% ({moisRef})", mois, fin);
            }
        }
        else
        {
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).RecetteTtc, "47199999", 'D', $"Recette TVA à {taux[i].Item1}% ({moisRef})", mois, fin);
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).EmolTtc / taux[i].Item2, param["GRPAR_COMPTA_EMOL_HT_" + taux[i].Item3], 'C', $"Emol. HT à {taux[i].Item1}% ({moisRef})", mois, fin);
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).ProvNUtil / taux[i].Item2, param["GRPAR_COMPTA_EMOL_HT_" + taux[i].Item3], 'C', $"Prov. non util. à {taux[i].Item1}% ({moisRef})", mois, fin);
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).Bodacc, param["GRPAR_COMPTA_DEB_BODACC"], 'C', $"BODACC à {taux[i].Item1}% ({moisRef})", mois, fin);
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).Inpi, param["GRPAR_COMPTA_DEB_INPI"], 'C', $"INPI à {taux[i].Item1}% ({moisRef})", mois, fin);
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).Debours, param["GRPAR_COMPTA_DEB_AUTRE_EXO"], 'C', $"Débours autres à {taux[i].Item1}% ({moisRef})", mois, fin);
            for (var i = 0; i < 4; i++) Mouvementer(piece, R(i).MtTva, param["GRPAR_COMPTA_TVA_" + taux[i].Item3], 'C', $"TVA à {taux[i].Item1}% ({moisRef})", mois, fin);
            foreach (var a in autres)
            {
                var t = Taux(a.Taux);
                var emol = await CompteTaux(a.Taux, "ARTTV_COMPTE_EMOL");
                Mouvementer(piece, a.RecetteTtc, "47199999", 'D', $"Recette TVA à {t}% ({moisRef})", mois, fin);
                Mouvementer(piece, a.EmolTtc / (1 + a.Taux / 100), emol, 'C', $"Emol. HT à {t}% ({moisRef})", mois, fin);
                Mouvementer(piece, a.ProvNUtil / (1 + a.Taux / 100), emol, 'C', $"Prov. non util. à {t}% ({moisRef})", mois, fin);
                Mouvementer(piece, a.Bodacc, param["GRPAR_COMPTA_DEB_BODACC"], 'C', $"BODACC à {t}% ({moisRef})", mois, fin);
                Mouvementer(piece, a.Inpi, param["GRPAR_COMPTA_DEB_INPI"], 'C', $"INPI à {t}% ({moisRef})", mois, fin);
                Mouvementer(piece, a.Debours, param["GRPAR_COMPTA_DEB_AUTRE_EXO"], 'C', $"Débours autres à {t}% ({moisRef})", mois, fin);
                Mouvementer(piece, a.MtTva, await CompteTaux(a.Taux, "ARTTV_COMPTE"), 'C', $"TVA à {t}% ({moisRef})", mois, fin);
            }
        }
        // L'équilibre de la DERNIÈRE pièce (:3121-3146) : un écart de 10 centimes au plus se porte au débit de sa première ligne.
        var solde = piece.Sum(l => l.Credit - l.Debit);
        if (decimal.Round(solde, 2) != 0)
        {
            if (Math.Abs(decimal.Round(solde, 2)) > 0.1m)
                return ($"La ventilation automatique de la TVA n'a pu créer une pièce équilibrée (Solde de la pièce : {solde.ToString("0.00", ComptaGenerale.Francais)}. La validation est interrompue.", []);
            piece[0] = piece[0] with { Debit = piece[0].Debit + decimal.Round(solde, 2) };
        }
        pieces.Add(piece);
        var numeros = new List<string>();
        foreach (var p in pieces.Where(p => p.Count > 0))
        {
            var (n, refus) = await PiecesComptablesV2.InsererAsync(geste, exercice.Code, journal, p, ct);
            if (n is null) return (refus, []);
            numeros.Add($"n° {n} au journal {journal} (ventilation)");
        }
        return (null, numeros);
    }

    /// <summary>La TVA collectée (4457, hors compte d'attente d'une SELARL) et déductible (4456) du début de l'exercice à la fin du mois (:2777-2833) ; en
    /// brouillon, avec les résultats du mois ; en définitif, la pièce de solde vers 44551000 ou 44567000 et les lignes figées (:2795-2860).</summary>
    private static async Task<(double Collectee, double Deductible, string? Refus, string? Piece)> SoldeAsync(GesteEnCours geste, ComptaGenerale.Exercice exercice,
        DateTime mois, string typeCompta, bool definitif, List<CalculTvaV2.Resultat> resultats, LectureTva lecture, CancellationToken ct)
    {
        var fin = CalculTvaV2.DernierJour(mois);
        var attente = await lecture.ParametreAsync("GRPAR_COMPTA_TVA_ATTENTE");
        var journal = await lecture.ParametreAsync("GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA");
        var moisRef = mois.ToString("MMMM yyyy", ComptaGenerale.Francais);
        var piece = new List<PiecesComptablesV2.Ligne>();
        var du = new SqlParameter("@du", exercice.Ouverture.Date);
        var au = new SqlParameter("@au", fin.AddDays(1).AddTicks(-1));
        var comptes = new List<(string Compte, double Montant)>();
        await using (var r = await geste.LireAsync($"""
            SELECT CLECR_NUMERO_COMPTE, ISNULL(SUM(CLECR_CREDIT - CLECR_DEBIT), 0) FROM v2.COMPTA_LIGNE_ECRITURE
            WHERE CLECR_DATE_COMPTABLE BETWEEN @du AND @au AND CLECR_NUMERO_COMPTE LIKE '4457%'{(typeCompta == "SELARL" ? " AND CLECR_NUMERO_COMPTE <> @attente" : "")}
            GROUP BY CLECR_NUMERO_COMPTE ORDER BY CLECR_NUMERO_COMPTE
            """, ct, du, au, new SqlParameter("@attente", attente)))
            while (await r.ReadAsync(ct)) comptes.Add((r.GetString(0), (double)r.GetDecimal(1)));
        var collectee = comptes.Sum(c => c.Montant);
        foreach (var (c, m) in comptes) if (definitif) Mouvementer(piece, m, c, 'D', $"Solde TVA collect. ({moisRef})", mois, fin);
        if (!definitif) collectee += resultats.Where(r => r.Taux > -1).Sum(r => r.MtTva);
        else
            await geste.EcrireAsync("UPDATE v2.COMPTA_LIGNE_ECRITURE SET CLECR_MODIFIABLE = 0 WHERE CLECR_DATE_COMPTABLE BETWEEN @du AND @au AND CLECR_NUMERO_COMPTE LIKE '4457%'", ct,
                new SqlParameter("@du", exercice.Ouverture.Date), new SqlParameter("@au", fin.AddDays(1).AddTicks(-1)));
        comptes.Clear();
        await using (var r = await geste.LireAsync("""
            SELECT CLECR_NUMERO_COMPTE, ISNULL(SUM(CLECR_DEBIT - CLECR_CREDIT), 0) FROM v2.COMPTA_LIGNE_ECRITURE
            WHERE CLECR_DATE_COMPTABLE BETWEEN @du AND @au AND CLECR_NUMERO_COMPTE LIKE '4456%' GROUP BY CLECR_NUMERO_COMPTE ORDER BY CLECR_NUMERO_COMPTE
            """, ct, new SqlParameter("@du", exercice.Ouverture.Date), new SqlParameter("@au", fin.AddDays(1).AddTicks(-1))))
            while (await r.ReadAsync(ct)) comptes.Add((r.GetString(0), (double)r.GetDecimal(1)));
        var deductible = comptes.Sum(c => c.Montant);
        if (!definitif) return (collectee, deductible, null, null);
        foreach (var (c, m) in comptes) Mouvementer(piece, m, c, 'C', $"Solde TVA déduct. ({moisRef})", mois, fin);
        await geste.EcrireAsync("UPDATE v2.COMPTA_LIGNE_ECRITURE SET CLECR_MODIFIABLE = 0 WHERE CLECR_DATE_COMPTABLE BETWEEN @du AND @au", ct,
            new SqlParameter("@du", exercice.Ouverture.Date), new SqlParameter("@au", fin.AddDays(1).AddTicks(-1)));
        if (collectee - deductible > 0) Mouvementer(piece, collectee - deductible, "44551000", 'C', $"TVA à décaisser ({moisRef})", mois, fin);
        else Mouvementer(piece, deductible - collectee, "44567000", 'D', $"Crédit de TVA ({moisRef})", mois, fin);
        var solde = piece.Sum(l => l.Credit - l.Debit);
        if (decimal.Round(solde, 2) != 0)
            return (collectee, deductible, $"Le solde automatique des comptes de TVA n'a pu créer une pièce équilibrée (Solde de la pièce : {solde.ToString("0.00", ComptaGenerale.Francais)}. La validation est interrompue.", null);
        if (piece.Count == 0) return (collectee, deductible, null, null);
        var (n, refus) = await PiecesComptablesV2.InsererAsync(geste, exercice.Code, journal, piece, ct);
        return n is null ? (collectee, deductible, refus, null) : (collectee, deductible, null, $"n° {n} au journal {journal} (solde des comptes de TVA)");
    }

    /// <summary>Le paiement de la TVA due (:2876-2925) : arrondie à l'euro, 44551000 au débit et la banque de la TVA au crédit, dans l'exercice du jour ; la
    /// lettre-chèque du fournisseur de 44551000 si le greffe la demande ; le solde de 44551000 contrôlé (au-delà d'un euro, l'alerte de RIG v2).</summary>
    private static async Task<((string? Refus, string? Piece) Paiement, string? Alerte)> PayerAsync(GesteEnCours geste, double due, DateTime mois, LectureTva lecture, CancellationToken ct)
    {
        var exercice = (await ComptaGenerale.ExercicesAsync(geste, ct)).FirstOrDefault(e => e.Etat is ComptaGenerale.Ouvert or ComptaGenerale.PreCloture
            && e.Ouverture.Date <= geste.Maintenant.Date && geste.Maintenant.Date <= (e.Cloture ?? DateTime.MaxValue).Date);
        if (exercice is null) return (("Aucun exercice ouvert ne contient la date du jour : le paiement ne peut pas être écrit.", null), null);
        var journal = await lecture.ParametreAsync("GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA");
        var banque = await lecture.ParametreAsync("GRPAR_COMPTA_COMPTE_BANQUE_PAIEMENT_TVA");
        var moisRef = mois.ToString("MMMM yyyy", ComptaGenerale.Francais);
        var montant = Math.Round(due, 0, MidpointRounding.ToEven);
        var piece = new List<PiecesComptablesV2.Ligne>();
        Mouvementer(piece, montant, "44551000", 'D', $"Paiement TVA ({moisRef})", mois, geste.Maintenant);
        Mouvementer(piece, montant, banque, 'C', $"Paiement TVA ({moisRef})", mois, geste.Maintenant);
        string? alerte = null;
        if (piece.Count > 1 && await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_LC_SI_PAIE_TVA", ct) is { } lc && Convert.ToBoolean(lc, CultureInfo.InvariantCulture))
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) CFOUR_ID_CFOUR FROM v2.COMPTA_FOURNISSEUR WHERE CFOUR_NUMERO_COMPTE_ASSOCIE = '44551000'", ct);
            if (await r.ReadAsync(ct)) piece[1] = piece[1] with { FournisseurLc = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) };
            else alerte = "Vos paramètres indiquent que vous souhaitez la création automatique d'une lettre-chèque lors du paiement de la TVA. Cependant, aucun fournisseur n'est associé au compte 'TVA à décaisser' (44551000). La validation se poursuit SANS la lettre-chèque.";
        }
        if (piece.Count == 0) return ((null, null), alerte);
        var (n, refus) = await PiecesComptablesV2.InsererAsync(geste, exercice.Code, journal, piece, ct);
        if (n is null) return ((refus, null), alerte);
        await using (var r = await geste.LireAsync("""
            SELECT ISNULL(SUM(l.CLECR_DEBIT - l.CLECR_CREDIT), 0) FROM v2.COMPTA_LIGNE_ECRITURE AS l INNER JOIN v2.COMPTA_EXERCICE AS e ON e.CEXER_CODE_EXERCICE = l.CLECR_CODE_EXERCICE
            WHERE l.CLECR_NUMERO_COMPTE = '44551000' AND e.CEXER_ETAT_COMPTABLE <> 'Clôturé'
            """, ct))
            if (await r.ReadAsync(ct) && Math.Abs(decimal.Round(r.GetDecimal(0), 2)) > 1)
                alerte = (alerte is null ? "" : alerte + " ") + $"Le compte 44551000 TVA à décaisser devrait être soldé après votre paiement. Pourtant, son solde est de {r.GetDecimal(0).ToString("0.00", ComptaGenerale.Francais)}.";
        return ((null, $"n° {n} au journal {journal} (paiement de la TVA, {montant.ToString("0", ComptaGenerale.Francais)} €)"), alerte);
    }

    /// <summary>m_TVACrystal (:3233-3383) : « Edition mensuelle : <mois> », Expresso_TVAEtat.rpt, posé dans la file des éditions ; REQUETE relit les lignes
    /// de l'état (la ##ComptaTVA de RIG v2) en VALUES.</summary>
    private static async Task<EditionGeste> EtatMensuelAsync(GesteEnCours geste, LectureTva.Etat etat, CancellationToken ct)
    {
        var titre = $"Edition mensuelle : {etat.Mois.ToString("MMMM yyyy", ComptaGenerale.Francais)}";
        static string Sql(string s) => s.Replace("'", "''", StringComparison.Ordinal);
        static string M(decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);
        var requete = etat.Lignes.Count == 0
            ? "SELECT CAST(NULL AS varchar(8)) AS COMPTE, CAST(NULL AS varchar(255)) AS LIBELLE, CAST(0 AS decimal(13,3)) AS DEBIT, CAST(0 AS decimal(13,3)) AS CREDIT, CAST(NULL AS varchar(100)) AS MOISTVA WHERE 1 = 0"
            : $"SELECT COMPTE, LIBELLE, DEBIT, CREDIT, MOISTVA FROM (VALUES {string.Join(", ", etat.Lignes.Select(l => $"('{Sql(l.Compte)}', '{Sql(l.Libelle)}', {M(l.Debit)}, {M(l.Credit)}, '{Sql(etat.MoisTva)}')"))}) AS T(COMPTE, LIBELLE, DEBIT, CREDIT, MOISTVA) WHERE DEBIT <> 0 OR CREDIT <> 0";
        var collectee = etat.Lignes.Where(l => l.Compte.StartsWith("4457", StringComparison.Ordinal)).Sum(l => l.Credit - l.Debit);
        var deductible = etat.Lignes.Where(l => l.Compte.StartsWith("4456", StringComparison.Ordinal)).Sum(l => l.Debit - l.Credit);
        var (_, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat("JTVA", titre, "Expresso_TVAEtat.rpt", requete, etat.Lignes.Count,
            collectee - deductible, new Dictionary<string, decimal> { ["TVA_COLLECTEE"] = collectee, ["TVA_DEDUCTIBLE"] = deductible }), "", ct);
        return edition;
    }

    /// <summary>m_TVAControleCrystal (:3385-3658) : « Contrôle TVA mensuelle : <mois> », Expresso_TVAControle.rpt -- les comptes de classe 7 du mois (et
    /// leurs lignes antérieures créées depuis la dernière validation), avec les résultats du mois en brouillon (et en définitif pour une SELARL).</summary>
    private static async Task<EditionGeste> ControleAsync(GesteEnCours geste, DateTime mois, string typeCompta, bool definitif, List<CalculTvaV2.Resultat> resultats,
        double tvaCollectee, LectureTva lecture, CancellationToken ct)
    {
        var fin = CalculTvaV2.DernierJour(mois);
        DateTime? derniere = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) PMFCT_DATE_MISE_A_JOUR FROM v2.PARAMETRE_FACTURATION WHERE PMFCT_IDENTIFIANT LIKE 'T%9' AND PMFCT_IDENTIFIANT <> @t ORDER BY PMFCT_DATE_MISE_A_JOUR DESC
            """, ct, new SqlParameter("@t", $"T{mois:MMyyyy}9")))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) derniere = r.GetDateTime(0);
        var p = new Dictionary<string, string>();
        foreach (var c in new[] { "GRPAR_COMPTA_EMOL_HT_186", "GRPAR_COMPTA_EMOL_HT_196", "GRPAR_COMPTA_EMOL_HT_206", "GRPAR_COMPTA_EMOL_HT_20", "GRPAR_COMPTA_DEB_BODACC",
                                  "GRPAR_COMPTA_DEB_INPI", "GRPAR_COMPTA_DEB_AUTRE_EXO" })
            p[c] = await lecture.ParametreAsync(c);
        var comptes = new List<(string Compte, string Libelle, double Taux)>();
        await using (var r = await geste.LireAsync("""
            SELECT c.CCPTE_NUMERO_COMPTE, c.CCPTE_LIBELLE, ISNULL(t.ARTTV_TAUX_TVA, 0) FROM v2.COMPTA_COMPTE AS c LEFT OUTER JOIN v2.ARTICLE_TVA AS t ON c.CCPTE_ID_TVA = t.ARTTV_ID_ARTTV
            WHERE c.CCPTE_NUMERO_COMPTE LIKE '7%' GROUP BY c.CCPTE_NUMERO_COMPTE, c.CCPTE_LIBELLE, t.ARTTV_TAUX_TVA ORDER BY c.CCPTE_NUMERO_COMPTE
            """, ct))
            while (await r.ReadAsync(ct)) comptes.Add((r.GetString(0).Trim(), r.GetString(1), Convert.ToDouble(r.GetValue(2), CultureInfo.InvariantCulture)));
        CalculTvaV2.Resultat R(int i) => resultats.Count > i ? resultats[i] : new CalculTvaV2.Resultat(0, 0, 0, 0, 0, 0, 0);
        var autres = resultats.Skip(4).Where(r => r.Taux > -1).ToList();
        var lignes = new List<(string Compte, string Libelle, decimal Debit, decimal Credit, double Taux)>();
        var avecResultats = !definitif || typeCompta == "SELARL";
        foreach (var (compte, libelle, taux) in comptes)
        {
            double debit = 0, credit = 0;
            await using (var r = await geste.LireAsync($"""
                SELECT ISNULL(SUM(CLECR_DEBIT), 0), ISNULL(SUM(CLECR_CREDIT), 0) FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_NUMERO_COMPTE = @c
                  AND (((CLECR_DATE_COMPTABLE BETWEEN @du AND @au) OR CLECR_DATE_COMPTABLE IS NULL)
                       {(derniere is null ? "" : "OR ((CLECR_DATE_COMPTABLE < @du AND CLECR_DATE_CREATION >= @derniere) OR CLECR_DATE_COMPTABLE IS NULL)")})
                  {(typeCompta == "SELARL" && definitif ? "AND CLECR_LIBELLE NOT LIKE 'Transfert auto.%' AND CLECR_CODE_JOURNAL <> 'CLOTURE'" : "")}
                GROUP BY CLECR_NUMERO_COMPTE
                """, ct, new SqlParameter("@c", compte), new SqlParameter("@du", mois), new SqlParameter("@au", fin), new SqlParameter("@derniere", (object?)derniere ?? DBNull.Value)))
                if (await r.ReadAsync(ct)) { debit = (double)r.GetDecimal(0); credit = (double)r.GetDecimal(1); }
            if (avecResultats)
            {
                void Ajouter(double v, double diviseur = 1) { if (v > 0) credit += v / diviseur; else debit += v * -1 / diviseur; }
                if (compte == p["GRPAR_COMPTA_EMOL_HT_186"]) Ajouter(R(0).EmolTtc + R(0).ProvNUtil, 1.186);
                else if (compte == p["GRPAR_COMPTA_EMOL_HT_196"]) Ajouter(R(1).EmolTtc + R(1).ProvNUtil, 1.196);
                else if (compte == p["GRPAR_COMPTA_EMOL_HT_206"]) Ajouter(R(2).EmolTtc + R(2).ProvNUtil, 1.206);
                else if (compte == p["GRPAR_COMPTA_EMOL_HT_20"]) Ajouter(R(3).EmolTtc + R(3).ProvNUtil, 1.2);
                else if (compte == p["GRPAR_COMPTA_DEB_BODACC"]) Ajouter(resultats.Where(x => x.Taux > -1).Sum(x => x.Bodacc));
                else if (compte == p["GRPAR_COMPTA_DEB_INPI"])
                {
                    var inpi = resultats.Where(x => x.Taux > -1).Sum(x => x.Inpi);
                    // En brouillon, RIG v2 écrit « dblCredit = dblDebit + dblTempo » (:3571) : la coquille est gardée, l'état est le sien.
                    if (inpi > 0) credit = definitif ? credit + inpi : debit + inpi; else debit += inpi * -1;
                }
                else if (compte == p["GRPAR_COMPTA_DEB_AUTRE_EXO"]) Ajouter(resultats.Where(x => x.Taux > -1).Sum(x => x.Debours));
                else
                    foreach (var a in autres)
                    {
                        await using var r = await geste.LireAsync("SELECT TOP (1) ARTTV_COMPTE_EMOL FROM v2.ARTICLE_TVA WHERE ARTTV_TAUX_TVA = @t AND (ARTTV_COMPTE IS NOT NULL OR ARTTV_COMPTE_EMOL IS NOT NULL)", ct,
                            new SqlParameter("@t", a.Taux));
                        if (await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0).Trim() == compte) Ajouter(a.EmolTtc + a.ProvNUtil, 1 + a.Taux / 100);
                    }
            }
            var d = (decimal)Math.Round(debit, 2, MidpointRounding.ToEven);
            var c = (decimal)Math.Round(credit, 2, MidpointRounding.ToEven);
            if (d != 0 || c != 0) lignes.Add((compte, libelle, d, c, taux));
        }
        var moisTva = mois.ToString("MMMM yyyy", ComptaGenerale.Francais).ToUpper(ComptaGenerale.Francais);
        static string Sql(string s) => s.Replace("'", "''", StringComparison.Ordinal);
        static string Mt(decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);
        var tva = ((decimal)tvaCollectee).ToString("0.000", CultureInfo.InvariantCulture);
        var requete = lignes.Count == 0
            ? "SELECT CAST(NULL AS varchar(8)) AS COMPTE, CAST(NULL AS varchar(255)) AS LIBELLE, CAST(0 AS decimal(13,3)) AS DEBIT, CAST(0 AS decimal(13,3)) AS CREDIT, CAST(0 AS decimal(13,3)) AS TAUX, CAST(NULL AS varchar(100)) AS MOISTVA, CAST(0 AS decimal(13,3)) AS TVACOLLECTEE WHERE 1 = 0"
            : $"SELECT COMPTE, LIBELLE, DEBIT, CREDIT, TAUX, MOISTVA, TVACOLLECTEE FROM (VALUES {string.Join(", ", lignes.Select(l => $"('{Sql(l.Compte)}', '{Sql(l.Libelle)}', {Mt(l.Debit)}, {Mt(l.Credit)}, {l.Taux.ToString("0.###", CultureInfo.InvariantCulture)}, '{Sql(moisTva)}', {tva})"))}) AS T(COMPTE, LIBELLE, DEBIT, CREDIT, TAUX, MOISTVA, TVACOLLECTEE)";
        var titre = $"Contrôle TVA mensuelle : {mois.ToString("MMMM yyyy", ComptaGenerale.Francais)}";
        var (_, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat("JTVA", titre, "Expresso_TVAControle.rpt", requete, lignes.Count,
            lignes.Sum(l => l.Credit - l.Debit), new Dictionary<string, decimal> { ["TVA_COLLECTEE"] = (decimal)tvaCollectee }), "", ct);
        return edition;
    }

    /// <summary>La ville du greffe (g_Greffe_Ville de RIG v2 : CODE_GREFFE de INFO_GREFFE), pour le titre et le nom du classeur.</summary>
    private static async Task<string> VilleGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.CODE_GREFFE", ct)).Contains("R_CODEGREFFE_VILLE") || (await EditionsV2.ColonnesAsync(geste, "v2.INFO_GREFFE", ct)).Count == 0)
            return "";
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(cg.R_CODEGREFFE_VILLE, '') FROM v2.INFO_GREFFE AS ig JOIN v2.CODE_GREFFE AS cg ON cg.R_CODEGREFFE_VALEUR = ig.CODE_GREFFE
            """, ct);
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : "";
    }

    /// <summary>m_RenvoyerListeMoisProbleme (frmComptaEdition.frm:3660-3690), au caractère près (l'année de la ligne suivante s'insère avant la virgule).</summary>
    internal static string ListeMoisProbleme(IReadOnlyList<(int Mois, int Annee)> mois)
    {
        var res = "";
        var anneePrec = "";
        foreach (var (m, a) in mois)
        {
            var annee = a.ToString(CultureInfo.InvariantCulture);
            if (res.Length > 0)
            {
                if (annee != anneePrec) res += " " + annee;
                res += ", ";
            }
            if (annee != anneePrec) anneePrec = annee;
            res += new DateTime(a, m, 1).ToString("MMMM", ComptaGenerale.Francais);
        }
        return res.Length > 0 ? res + " " + anneePrec : res;
    }
}

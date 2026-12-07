// fix-ok: cause mesurée à la compilation (compile-1.log) : CS0101, « CriteresRelance » existe déjà dans l espace de noms (LecteurRelancesComptesAnnuels.cs:414) ; renommé CriteresListeFactures (compile-2.log : exit 0). Le nom et la forme ne changent pas ce que le lecteur rend.
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LA RELANCE DES FACTURES IMPAYEES DE L'EXPRESSO (PROC_FIMP, plan-0b5d53ce, lot 21, 04/12/2026). Lecteur : LecteurRelancesFactures.
// Abaissement du niveau de relance par lot : EcrivainRelancesFactures.cs. Descripteur : Pont/EcransGeneres/ExpressoClients.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso, frmRelFacImp.frm.
//   - les affaires retenues (#LA, :2538-2557) : une affaire qui a une facture de la période (FACTU_DATE_CREATION, jour inclus)
//     ou de la liste de numéros ; clients autres que « C » (CLIEN_TYPE <> 'C') ; niveau de relance (FACTU_NIVEAU_RELANCE, :2557) ;
//   - le reste dû du couple affaire / client : imputation des règlements (ventilations) et des avoirs sur ses factures, portage de
//     RIG v2 (RIG\DLL\Processus\PROC_FIMP\Metier\ImputationFacturesImpayees.cs, classe ImputationRelances ci-dessous) ;
//   - le seuil par défaut : EXPRESSO_RELANCE, sinon GRPAR_ROMPU, sinon 0 (OPE_CRITERES, GetSeuilParDefaut) ; le plafond : aucun.
// Une recherche par numéro de facture ignore la période, le niveau, le client, les montants et le texte (VB6 :2546-2551) : le seuil
// passe à 0,01 € et tout reste dû du couple est retenu (RIG v2 : « le numéro est le seul critère »).
//
// NON REPRIS (à porter, pas encore lu) : les filtres « INPI », « Classique » et « Utilisateur » de frmRelFacImp (chkINPI :302, chkListeINPI
// :156, la relance classique :319, CboUtilisateur :434 : leur requête VB6 n'est pas encore portée) ; le mode Créances, la complétion des numéros
// (« 650 » -> « 26-000650 ») et la préférence du numéro de demande qui porte une arrivée (RIG v2 DemandeRetenue : ici la plus petite affaire) ;
// les lettres de relance (lot 40) et le passage en perte (lot 22).
// HORS VB6 (vérifié) : les factures de frais de relance (articles TFREL, RIG v2 #TF / #FR / #PF) n'existent pas dans RIG_Factu_Expresso (aucune
// occurrence de TFREL ni de « frais » dans frmRelFacImp.frm) : pas un geste de cet écran. Le VB6 n'écrit pas d'historique de relance (voir
// EcrivainRelancesFactures.cs). Une date de début après la date de fin, ou un critère qui ne se lit pas, rend une liste vide (VB6 demande
// d'inverser les dates : la V3 ne pose pas la question).
// ============================================================

/// <summary>Une facture d'un couple affaire / client (clients autres que « C »), avec la ventilation du couple.</summary>
internal sealed record FactureDuCouple(int Affaire, int IdClient, string Numero, DateTime DateCreation, decimal Montant, int Niveau,
    string Abrege, string Nom, decimal VentileCouple);

/// <summary>Une facture restant due, avec le montant relancé (ImputationRelances.CalculerRestantDu).</summary>
internal sealed record FactureImpayee(FactureDuCouple Facture, decimal RestantDu);

/// <summary>
/// Répartit les règlements et les avoirs d'un couple sur ses factures et dit lesquelles restent dues : portage de
/// ImputationFacturesImpayees.Imputer de RIG v2, sans les frais de relance ni INPI (voir l'en-tête). Une facture n'est lue qu'une fois.
/// </summary>
internal static class ImputationRelances
{
    /// <param name="factures">Les factures des couples, triées par affaire, client puis numéro : cet ordre décide quelle facture est soldée en premier.</param>
    /// <param name="seuil">Seuil du reste dû d'un couple, et du montant d'une facture pour qu'elle soit retenue.</param>
    /// <param name="plafond">Reste dû maximum d'un couple (au-delà, le couple n'est pas retenu).</param>
    /// <param name="dansLaPeriode">Vrai si la facture entre dans la période demandée (toujours vrai en recherche par numéro).</param>
    public static List<FactureImpayee> Imputer(IReadOnlyList<FactureDuCouple> factures, decimal seuil, decimal plafond,
        Func<FactureDuCouple, bool> dansLaPeriode)
    {
        var impayees = new List<FactureImpayee>();
        int debut = 0;
        while (debut < factures.Count)
        {
            int fin = debut + 1;
            while (fin < factures.Count && factures[fin].Affaire == factures[debut].Affaire && factures[fin].IdClient == factures[debut].IdClient)
                fin++;
            ImputerCouple(factures, debut, fin, seuil, plafond, dansLaPeriode, impayees);
            debut = fin;
        }
        return impayees;
    }

    private static void ImputerCouple(IReadOnlyList<FactureDuCouple> factures, int debut, int fin, decimal seuil, decimal plafond,
        Func<FactureDuCouple, bool> dansLaPeriode, List<FactureImpayee> impayees)
    {
        decimal totalFacture = 0m, totalAvoir = 0m;
        for (int k = debut; k < fin; k++)
        {
            totalFacture += factures[k].Montant;
            if (factures[k].Montant < 0m) totalAvoir += factures[k].Montant;
        }
        decimal ventileCouple = factures[debut].VentileCouple;
        // Le couple n'est retenu que si son reste dû est dans les bornes (ImputationFacturesImpayees.cs:103-109).
        decimal reste = Math.Round(totalFacture - ventileCouple, 2, MidpointRounding.AwayFromZero);
        if (reste < seuil || reste > plafond) return;
        // Un avoir compte comme un règlement de plus, sans être rattaché à une facture (:110-118).
        if (totalAvoir < 0m) ventileCouple -= totalAvoir;
        decimal solde = ventileCouple;
        decimal soldeApresDernierePrise = 0m;
        for (int k = debut; k < fin; k++)
        {
            var facture = factures[k];
            // Seules les factures (montant > 0) sont imputées : les avoirs sont déjà dans le ventilé (RIG v2 : FACTU_MONTANT_TTC > 0).
            if (facture.Montant <= 0m) continue;
            solde -= facture.Montant;
            // Soldée : le règlement la couvre (:124-132). Le solde d'après-dernière-prise n'est pas mis à jour (comme RIG v2).
            if (solde > -seuil || solde >= 0m) continue;
            if (facture.Montant >= seuil && dansLaPeriode(facture))
                impayees.Add(new FactureImpayee(facture, CalculerRestantDu(facture.Montant, ventileCouple, solde, soldeApresDernierePrise)));
            soldeApresDernierePrise = solde;
        }
    }

    /// <summary>
    /// Le montant relancé : la première facture non soldée du couple ne porte que le manque constaté, les suivantes leur montant
    /// entier. Si le ventilé est négatif, le plus grand des deux montants (ImputationFacturesImpayees.cs:183-194).
    /// </summary>
    internal static decimal CalculerRestantDu(decimal montant, decimal ventileCouple, decimal solde, decimal soldeApresDernierePrise)
    {
        if (soldeApresDernierePrise != 0m) return montant;
        decimal manque = -solde;
        if (ventileCouple < 0m) return manque > montant ? manque : montant;
        return manque > montant ? montant : manque;
    }
}

/// <summary>Les critères de la liste, lus comme OPE_CRITERES. Une valeur qui ne se lit pas rend null : liste vide.</summary>
internal sealed record CriteresListeFactures(string? Numeros, int? Niveau, decimal? Minimum, decimal? Maximum, DateTime Debut, DateTime Fin,
    string? Client, string? Texte)
{
    public bool ParNumero => Numeros is not null;

    public static CriteresListeFactures? Lire(RechercheEcran recherche, DateTime aujourdhui)
    {
        var numeros = LireNumeros(recherche.Critere(LecteurRelancesFactures.CritereNumeros));
        // Recherche par numéro : le numéro est le seul critère (VB6 :2546-2551 ; RIG v2 garde parNumero).
        if (numeros is not null)
            return new CriteresListeFactures(numeros, null, null, null, DateTime.MinValue, DateTime.MaxValue, null, null);

        // « Tous » (la valeur par défaut, VB6 « * Tous * ») ne filtre pas ; « 0 » à « 3 » filtrent (« 3 - mise en demeure » aussi).
        int? niveau = null;
        var niveauTexte = Nettoye(recherche.Critere(LecteurRelancesFactures.CritereNiveau));
        if (niveauTexte is not null && !niveauTexte.Equals("Tous", StringComparison.OrdinalIgnoreCase))
        {
            if (niveauTexte[0] < '0' || niveauTexte[0] > '3') return null;
            niveau = niveauTexte[0] - '0';
        }
        if (!LireMontant(recherche.Critere(LecteurRelancesFactures.CritereMinimum), out var minimum)) return null;
        if (!LireMontant(recherche.Critere(LecteurRelancesFactures.CritereMaximum), out var maximum)) return null;
        // Période : par défaut, du 1er du mois à aujourd'hui (VB6 dtpDateDebut / dtpDateFin).
        if (!LireDate(recherche.Critere(LecteurRelancesFactures.CritereDebut), new DateTime(aujourdhui.Year, aujourdhui.Month, 1), out var debut)
            || !LireDate(recherche.Critere(LecteurRelancesFactures.CritereFin), aujourdhui.Date, out var fin)
            || debut > fin)
            return null;
        return new CriteresListeFactures(null, niveau, minimum, maximum, debut, fin,
            Nettoye(recherche.Critere(LecteurRelancesFactures.CritereClient)), Nettoye(recherche.Texte));
    }

    /// <summary>« F21R0001, F21R0002 » ou « F21R0001;F21R0002 » : les numéros saisis, séparés par des virgules ; null s'il n'y en a aucun.</summary>
    private static string? LireNumeros(string? texte)
    {
        var morceaux = (texte ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return morceaux.Length == 0 ? null : string.Join(',', morceaux);
    }

    /// <summary>Un montant de critère : vide = absent (vrai, sans valeur) ; un texte qui ne se lit pas = faux.</summary>
    private static bool LireMontant(string? texte, out decimal? montant)
    {
        montant = null;
        if (string.IsNullOrWhiteSpace(texte)) return true;
        montant = CriteresConsultation.Montant(texte);
        return montant is not null;
    }

    /// <summary>Une date de critère : vide = la date par défaut ; un texte qui ne se lit pas = faux.</summary>
    private static bool LireDate(string? texte, DateTime defaut, out DateTime date)
    {
        date = defaut;
        if (string.IsNullOrWhiteSpace(texte)) return true;
        var lue = CriteresConsultation.Date(texte);
        if (lue is null) return false;
        date = lue.Value;
        return true;
    }

    private static string? Nettoye(string? texte) => string.IsNullOrWhiteSpace(texte) ? null : texte.Trim();
}

/// <summary>La liste des factures impayées (PROC_FIMP) : lecture comme « Charger » de frmRelFacImp, avec l'imputation du reste dû.</summary>
internal sealed class LecteurRelancesFactures : IRechercheEcran
{
    public string Procedure => "PROC_FIMP";

    /// <summary>Le groupe unique de la liste (le descripteur n'en nomme qu'un).</summary>
    internal const string Groupe = "Factures impayées";

    // Les critères, au mot près du descripteur (Pont/EcransGeneres/ExpressoClients.cs).
    internal const string CritereNiveau = "Niveau de relance", CritereClient = "Client", CritereNumeros = "Numéros de facture",
                          CritereMinimum = "Montant minimum", CritereMaximum = "Montant maximum",
                          CritereDebut = "Date de début", CritereFin = "Date de fin";

    public IReadOnlyCollection<string> Criteres { get; } =
        [CritereNiveau, CritereClient, CritereNumeros, CritereMinimum, CritereMaximum, CritereDebut, CritereFin];

    /// <summary>Recherche par numéro : seuil du reste dû au centime (RIG v2 SEUIL_RECHERCHE_PAR_NUMERO).</summary>
    private const decimal SeuilRechercheParNumero = 0.01m;

    /// <summary>Reste dû maximum quand le critère est vide (RIG v2 PLAFOND_PAR_DEFAUT, repris du VB6).</summary>
    private const decimal PlafondParDefaut = 999999999m;

    /// <summary>Les factures des clients autres que « C », avec leur affaire (demande retenue : la plus petite affaire).</summary>
    private const string FacturesSql = """
        SELECT f.FACTU_NUMERO_FACTURE AS Numero, f.FACTU_DATE_CREATION AS DateCreation, f.FACTU_MONTANT_TTC AS Montant,
               f.FACTU_ID_CLIEN AS IdClient, ISNULL(f.FACTU_NIVEAU_RELANCE, 0) AS Niveau, c.Abrege, c.Nom, a.Affaire
        FROM v2.FACTURE AS f
        JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN AND c.Type <> 'C'
        CROSS APPLY (SELECT TOP (1) d.DMND_ID_AFFRE AS Affaire FROM v2.DEMANDE AS d
                     WHERE d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE AND d.DMND_ID_AFFRE IS NOT NULL
                     ORDER BY d.DMND_ID_AFFRE) AS a
        """;

    /// <summary>Les lignes lues : toutes les factures des couples dont l'affaire est dans la portée, avec la ventilation du couple.</summary>
    private static string RequeteSql(string portee) => $"""
        SELECT F.Affaire, F.IdClient, F.Numero, F.DateCreation, F.Montant, F.Niveau, F.Abrege, F.Nom, ISNULL(V.Montant, 0) AS Ventile
        FROM ({FacturesSql}) AS F
        LEFT JOIN (SELECT v.VENTI_ID_AFFRE AS Affaire, v.VENTI_ID_CLIEN AS IdClient, SUM(v.VENTI_MONTANT) AS Montant
                   FROM v2.VENTILATION AS v
                   WHERE v.VENTI_ID_AFFRE IN {portee}
                   GROUP BY v.VENTI_ID_AFFRE, v.VENTI_ID_CLIEN) AS V
            ON V.Affaire = F.Affaire AND V.IdClient = F.IdClient
        WHERE F.Affaire IN {portee}
        ORDER BY F.Affaire, F.IdClient, F.Numero
        """;

    /// <summary>frmRelFacImp : rien n'est chargé à l'ouverture, la recherche lance la liste (« Charger »).</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var criteres = CriteresListeFactures.Lire(recherche, aujourdhui);
        if (criteres is null) return new LignesLues([], 0);

        var seuil = criteres.ParNumero ? SeuilRechercheParNumero : criteres.Minimum ?? await SeuilParDefautAsync(baseGreffe, ct);
        var plafondReste = criteres.ParNumero || criteres.Maximum is null ? PlafondParDefaut : criteres.Maximum.Value;

        var factures = await LireFacturesAsync(baseGreffe, criteres, ct);
        if (criteres.Client is not null)
            factures = factures.Where(f => string.Equals(f.Abrege, criteres.Client, StringComparison.OrdinalIgnoreCase)).ToList();

        var impayees = ImputationRelances.Imputer(factures, seuil, plafondReste,
            f => criteres.ParNumero || f.DateCreation.Date >= criteres.Debut.Date && f.DateCreation.Date <= criteres.Fin.Date);
        if (criteres.Texte is not null)
            impayees = impayees.Where(i => i.Facture.Numero.Contains(criteres.Texte, StringComparison.OrdinalIgnoreCase)
                                        || i.Facture.Abrege.Contains(criteres.Texte, StringComparison.OrdinalIgnoreCase)).ToList();

        return new LignesLues(impayees.Take(plafond).Select(Ligne).ToList(), impayees.Count);
    }

    /// <summary>Une ligne : le numéro de facture, puis le client, la date, le montant, le restant dû et le niveau.</summary>
    private static LigneLue Ligne(FactureImpayee impayee)
    {
        var f = impayee.Facture;
        var etat = f.Niveau == 0 ? "AFaire" : f.Niveau >= 3 ? "Validee" : "EnCours";
        var precisions = FormeLigne.Joindre($"client {f.Abrege}", f.Nom, $"du {FormeLigne.Date(f.DateCreation)}",
            $"montant {CriteresConsultation.Euros(f.Montant)}", $"restant dû {CriteresConsultation.Euros(impayee.RestantDu)}",
            $"niveau {f.Niveau}");
        return new LigneLue(f.Numero, precisions, Groupe, etat, []) { Id = f.Numero };
    }

    /// <summary>Le seuil par défaut du reste dû : EXPRESSO_RELANCE, sinon GRPAR_ROMPU, sinon 0 (OPE_CRITERES.GetSeuilParDefaut).</summary>
    private static async Task<decimal> SeuilParDefautAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        decimal? expresso = null, rompu = null;
        await using var r = await LectureV2.LireAsync(baseGreffe,
            "SELECT Colonne, CONVERT(nvarchar(100), Valeur) FROM soc.ParametreGreffe WHERE Colonne IN ('EXPRESSO_RELANCE', 'GRPAR_ROMPU')", ct);
        while (await r.ReadAsync(ct))
        {
            var valeur = r.IsDBNull(1) ? "" : r.GetString(1).Trim().Replace(',', '.');
            if (!decimal.TryParse(valeur, NumberStyles.Number, CultureInfo.InvariantCulture, out var montant)) continue;
            if (r.GetString(0) == "EXPRESSO_RELANCE") expresso = montant;
            else rompu = montant;
        }
        return expresso ?? rompu ?? 0m;
    }

    /// <summary>Les factures des couples de la portée, triées par affaire, client puis numéro.</summary>
    private static async Task<List<FactureDuCouple>> LireFacturesAsync(SqlConnection baseGreffe, CriteresListeFactures criteres, CancellationToken ct)
    {
        // La portée : les affaires qui ont une facture au critère (la période et le niveau, ou la liste de numéros).
        var condition = criteres.ParNumero
            ? "p.Numero IN (SELECT value FROM STRING_SPLIT(@numeros, ','))"
            : "p.DateCreation >= @debut AND p.DateCreation < @finSuivant" + (criteres.Niveau is not null ? " AND p.Niveau = @niveau" : "");
        var portee = $"(SELECT DISTINCT p.Affaire FROM ({FacturesSql}) AS p WHERE {condition})";

        var parametres = new List<SqlParameter>();
        if (criteres.ParNumero) parametres.Add(new SqlParameter("@numeros", criteres.Numeros));
        else
        {
            parametres.Add(new SqlParameter("@debut", criteres.Debut));
            parametres.Add(new SqlParameter("@finSuivant", criteres.Fin.Date.AddDays(1)));
            if (criteres.Niveau is { } niveau) parametres.Add(new SqlParameter("@niveau", niveau));
        }

        var lues = new List<FactureDuCouple>();
        await using var r = await LectureV2.LireAsync(baseGreffe, RequeteSql(portee), ct, parametres.ToArray());
        while (await r.ReadAsync(ct))
        {
            lues.Add(new FactureDuCouple(
                Convert.ToInt32(r["Affaire"], CultureInfo.InvariantCulture), Convert.ToInt32(r["IdClient"], CultureInfo.InvariantCulture),
                FormeLigne.Texte(r, "Numero"), (DateTime)r["DateCreation"], Convert.ToDecimal(r["Montant"], CultureInfo.InvariantCulture),
                Convert.ToInt32(r["Niveau"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Nom"),
                Convert.ToDecimal(r["Ventile"], CultureInfo.InvariantCulture)));
        }
        return lues;
    }
}
